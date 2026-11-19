using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using AudioPlugin = EtgMultiplayer.EtgMultiplayerPlugin;
using AudioWire = EtgMultiplayer.AuthoredAudioDeliveryWire;

public static partial class AudioCaptureTests
{
    private sealed class AudioChildFixture
    {
        internal AudioPlugin host;
        internal AIActor actor;
        internal tk2dSpriteAnimator source;
        internal AudioAnimatorListener listener;
        internal int site;
        internal float now;
        internal readonly List<AudioPlugin> clients = new List<AudioPlugin>();
        internal readonly List<ulong> streams = new List<ulong>();
        internal readonly List<List<AudioWire.Frame>> received = new List<List<AudioWire.Frame>>();
    }

    private static AudioWire.Frame ChildRead(byte[] packet)
    {
        AudioWire.Frame frame;
        Require(AudioWire.TryRead(packet, EtgMultiplayer.AudioFixtureProtocol.Revision, out frame), "child-wire");
        return frame;
    }

    private static void ChildExchange(AudioChildFixture fixture, bool playbackMayWait = false)
    {
        fixture.now += 0.1f;
        Pump(fixture.host, fixture.now);
        foreach (byte[] packet in fixture.host.fixtureSent)
        {
            AudioWire.Frame frame = ChildRead(packet);
            int receiver = fixture.streams.IndexOf(frame.Stream);
            Require(receiver >= 0, "child-stream-routing");
            fixture.received[receiver].Add(frame);
            Feed(fixture.clients[receiver], packet);
        }
        fixture.host.fixtureSent.Clear();
        for (int receiver = 0; receiver < fixture.clients.Count; receiver++)
        {
            AudioPlugin client = fixture.clients[receiver];
            Pump(client, fixture.now);
            foreach (byte[] packet in client.fixtureSent)
                if (ChildRead(packet).Kind == AudioWire.Ack) Ack(fixture.host, packet, receiver + 1);
            client.fixtureSent.Clear();
            Require(Outbox(fixture.host, receiver + 1) == 0 && (playbackMayWait || Inbox(client) == 0),
                "child-delivery-drained-time-" + fixture.now + "-outbox-" + Outbox(fixture.host, receiver + 1)
                    + "-inbox-" + Inbox(client));
        }
    }

    private static AudioChildFixture ChildStart(int site, int peers, bool customEmitter)
    {
        AudioChildFixture fixture = new AudioChildFixture { host = New(), site = site };
        for (int receiver = 0; receiver < peers; receiver++)
        {
            fixture.host.FixturePeer(receiver + 1, false);
            fixture.clients.Add(Client());
            fixture.received.Add(new List<AudioWire.Frame>());
        }
        fixture.actor = new AIActor { EnemyGuid = "mech", healthHaver = new HealthHaver() };
        fixture.actor.gameObject.FixtureAttach(fixture.actor);
        fixture.host.FixtureEnemy(10, fixture.actor, 2);
        fixture.source = new tk2dSpriteAnimator();
        GameObject child = site < 3 ? new GameObject("vfx") : fixture.actor.gameObject;
        child.FixtureAttach(fixture.source);
        if (site < 3) child.transform.parent = fixture.actor.transform;
        else
        {
            fixture.source.aiActor = fixture.actor;
            fixture.actor.emitter = child;
            fixture.listener = new AudioAnimatorListener { aiActor = fixture.actor, spriteAnimator = fixture.source };
            child.FixtureAttach(fixture.listener);
            if (site == 4) fixture.source.CurrentClip = new tk2dSpriteAnimationClip();
        }
        fixture.source.emitter = customEmitter ? new GameObject("custom-audio") : child;
        Pump(fixture.host, 0f);
        IDictionary deliveries = (IDictionary)Get(fixture.host, "authoredAudioPeers");
        for (int receiver = 0; receiver < peers; receiver++)
        {
            object delivery = deliveries[new EtgMultiplayer.PeerHandle { id = receiver + 1 }];
            fixture.streams.Add((ulong)Member(Member(delivery, "sender"), "Stream"));
        }
        ChildExchange(fixture);
        AkSoundEngine.ResetPlaybackFixture();
        AudioPlugin.Instance = fixture.host;
        if (fixture.listener != null) StartListener(fixture.listener);
        if (site != 4) Play(site == 3 ? (object)fixture.actor : fixture.source, site);
        ChildExchange(fixture);
        Require(AkSoundEngine.registered.Count == peers && AkSoundEngine.stopped.Count == 0,
            "child-initial-open");
        foreach (AudioPlugin client in fixture.clients) Require(LiveEmitters(client) == 1, "child-initial-live");
        return fixture;
    }

    private static int ChildCount(AudioChildFixture fixture, int receiver, byte kind)
    {
        int count = 0;
        foreach (AudioWire.Frame frame in fixture.received[receiver]) if (frame.Kind == kind) count++;
        return count;
    }

    private static void RunAudioChildCases()
    {
        foreach (int captureSite in new[] { 1, 2 })
        {
            int site = captureSite;
            Test("child-source-root-substitution-is-invalid-site-" + site, delegate {
                AudioChildFixture fixture = ChildStart(site, 1, true);
                AudioPlugin.Instance = fixture.host;
                object owner = Invoke(fixture.host, "CaptureAuthoredAudioEnemyOwner", fixture.source, site);
                Require(ReferenceEquals(Member(owner, "sourceParent"), fixture.actor.transform)
                    && (string)Member(owner, "childSlot") == "vfx#0", "child-path-captured");
                Require((bool)Invoke(fixture.host, "AuthoredAudioEnemyOwnerCurrent", owner, fixture.source, site),
                    "child-actual-source-current");
                Require(!(bool)Invoke(fixture.host, "AuthoredAudioEnemyOwnerCurrent", owner, fixture.actor, 3),
                    "child-root-substitution-rejected");
            });
            Test("child-source-animator-disabled-keeps-lifetime-site-" + site, delegate {
                AudioChildFixture fixture = ChildStart(site, 3, true);
                fixture.source.enabled = false;
                for (int tick = 0; tick < 4; tick++) ChildExchange(fixture);
                Require(((IDictionary)Get(fixture.host, "authoredAudioEmitterIds")).Count == 1
                    && AkSoundEngine.stopped.Count == 0, "child-disabled-source-still-current");
                foreach (AudioPlugin client in fixture.clients)
                    Require(LiveEmitters(client) == 1, "child-disabled-source-does-not-end-emitter");
                UnityEngine.Object.Destroy(fixture.source);
                for (int tick = 0; tick < 4; tick++) ChildExchange(fixture);
                for (int receiver = 0; receiver < fixture.clients.Count; receiver++)
                    Require(ChildCount(fixture, receiver, AudioWire.End) == 1
                        && LiveEmitters(fixture.clients[receiver]) == 0, "child-destroyed-source-still-retires");
            });
            foreach (int peerCount in new[] { 1, 3 })
                foreach (bool custom in new[] { false, true })
                {
                    int peers = peerCount;
                    bool customEmitter = custom;
                    Test("child-live-site-" + site + "-peers-" + peers + "-custom-" + customEmitter, delegate {
                        AudioChildFixture fixture = ChildStart(site, peers, customEmitter);
                        for (int tick = 0; tick < 12; tick++)
                        {
                            fixture.source.emitter.transform.position = new Vector3(tick + 1, 2, 3);
                            if (tick == 4 || tick == 8)
                            {
                                AudioPlugin.Instance = fixture.host;
                                Play(fixture.source, site);
                            }
                            ChildExchange(fixture);
                            Require(((IDictionary)Get(fixture.host, "authoredAudioEmitterIds")).Count == 1,
                                "child-emitter-identity-retained");
                            foreach (AudioPlugin client in fixture.clients)
                                Require(LiveEmitters(client) == 1, "child-remains-live");
                        }
                        for (int receiver = 0; receiver < peers; receiver++)
                        {
                            Require(ChildCount(fixture, receiver, AudioWire.Open) == 1
                                && ChildCount(fixture, receiver, AudioWire.End) == 0
                                && ChildCount(fixture, receiver, AudioWire.Event) == 3
                                && ChildCount(fixture, receiver, AudioWire.Position) > 0, "child-live-delivery");
                            ulong emitterLease = 0, ownerLease = 0;
                            foreach (AudioWire.Frame frame in fixture.received[receiver])
                            {
                                if (frame.Kind == AudioWire.Open) continue;
                                if (emitterLease == 0) { emitterLease = frame.EmitterLease; ownerLease = frame.OwnerLease; }
                                Require(frame.EmitterLease == emitterLease && frame.OwnerLease == ownerLease
                                    && frame.Site == site, "child-stable-leases-and-site");
                            }
                        }
                        Require(AkSoundEngine.registered.Count == peers && AkSoundEngine.stopped.Count == 0
                            && AkSoundEngine.unregistered.Count == 0
                            && AkSoundEngine.calls == 3 * (peers + 1), "child-no-reopen-or-stop");
                    });
                }
            foreach (string mode in new[] { "source-parent", "source-destroyed", "emitter-disabled",
                "tracker-disabled", "emitter-destroyed", "emitter-parent", "owner-removed", "owner-replaced" })
            {
                string fault = mode;
                Test("child-retire-site-" + site + "-" + fault, delegate {
                    AudioChildFixture fixture = ChildStart(site, 3, true);
                    for (int tick = 0; tick < 3; tick++) ChildExchange(fixture);
                    Require(AkSoundEngine.stopped.Count == 0 && AkSoundEngine.registered.Count == 3,
                        "child-live-before-retirement");
                    if (fault == "source-parent") fixture.source.transform.parent = new GameObject().transform;
                    if (fault == "source-destroyed") UnityEngine.Object.Destroy(fixture.source);
                    if (fault == "emitter-disabled") fixture.source.emitter.FixtureEnable(false);
                    if (fault == "tracker-disabled") fixture.source.emitter.FixtureDisableComponents();
                    if (fault == "emitter-destroyed") UnityEngine.Object.Destroy(fixture.source.emitter);
                    if (fault == "emitter-parent") fixture.source.emitter.FixtureSignal("OnTransformParentChanged");
                    if (fault == "owner-removed") fixture.host.FixtureRemoveEnemy(10);
                    if (fault == "owner-replaced") fixture.host.FixtureEnemy(10, new AIActor(), 2);
                    for (int tick = 0; tick < 4; tick++) ChildExchange(fixture);
                    for (int receiver = 0; receiver < fixture.clients.Count; receiver++)
                        Require(ChildCount(fixture, receiver, AudioWire.Open) == 1
                            && ChildCount(fixture, receiver, AudioWire.End) == 1
                            && LiveEmitters(fixture.clients[receiver]) == 0, "child-retired-once");
                    Require(((IDictionary)Get(fixture.host, "authoredAudioEmitterIds")).Count == 0
                        && AkSoundEngine.stopped.Count == 3 && AkSoundEngine.unregistered.Count == 3,
                        "child-retirement-cleanup");
                });
            }
            foreach (bool ownerPool in new[] { false, true })
            {
                bool renewOwner = ownerPool;
                Test("child-pool-site-" + site + "-owner-" + renewOwner, delegate {
                    AudioChildFixture fixture = ChildStart(site, 3, false);
                    for (int tick = 0; tick < 3; tick++) ChildExchange(fixture);
                    Require(AkSoundEngine.stopped.Count == 0 && AkSoundEngine.registered.Count == 3,
                        "child-live-before-pool-reuse");
                    if (renewOwner)
                    {
                        AudioPlugin.Instance = fixture.host;
                        AudioPlugin.EnemyEnableHook(fixture.actor);
                    }
                    else
                    {
                        fixture.source.emitter.FixtureEnable(false);
                        fixture.source.emitter.FixtureEnable(true);
                    }
                    AudioPlugin.Instance = fixture.host;
                    Play(fixture.source, site);
                    for (int tick = 0; tick < 4; tick++) ChildExchange(fixture);
                    for (int receiver = 0; receiver < fixture.clients.Count; receiver++)
                    {
                        List<AudioWire.Frame> frames = fixture.received[receiver];
                        Require(frames.Count == 4 && frames[0].Kind == AudioWire.Open
                            && frames[1].Kind == AudioWire.Event && frames[2].Kind == AudioWire.End
                            && frames[3].Kind == AudioWire.Event, "child-pool-order");
                        Require(frames[1].EmitterLease == frames[2].EmitterLease
                            && frames[1].EmitterLease != frames[3].EmitterLease
                            && ((frames[1].OwnerLease != frames[3].OwnerLease) == renewOwner)
                            && LiveEmitters(fixture.clients[receiver]) == 1, "child-pool-new-lifetime");
                    }
                    Require(AkSoundEngine.registered.Count == 6 && AkSoundEngine.stopped.Count == 3
                        && AkSoundEngine.unregistered.Count == 3, "child-pool-cleanup");
                });
            }
        }
        foreach (int initialSite in new[] { 4, 3 })
            foreach (int peerCount in new[] { 1, 3 })
            {
                int firstSite = initialSite, peers = peerCount;
                Test("child-mixed-source-site-" + firstSite + "-peers-" + peers, delegate {
                    AudioChildFixture fixture = ChildStart(firstSite, peers, false);
                    int nextSite = firstSite == 4 ? 3 : 4;
                    AudioPlugin.Instance = fixture.host;
                    if (nextSite == 3) Play(fixture.actor, 3);
                    else fixture.source.AnimationEventTriggered(fixture.source, new tk2dSpriteAnimationClip(), 0);
                    ChildExchange(fixture);
                    foreach (List<AudioWire.Frame> frames in fixture.received)
                        Require(frames.Count == 3 && frames[1].Site == firstSite && frames[2].Site == nextSite
                            && frames[1].EmitterLease == frames[2].EmitterLease, "child-mixed-capture-shares-emitter");
                    UnityEngine.Object.Destroy(fixture.listener);
                    for (int tick = 0; tick < 4; tick++) ChildExchange(fixture);
                    AudioPlugin.Instance = fixture.host;
                    Play(fixture.actor, 3);
                    ChildExchange(fixture);
                    for (int tick = 0; tick < 4; tick++) ChildExchange(fixture);
                    for (int receiver = 0; receiver < peers; receiver++)
                    {
                        Require(LiveEmitters(fixture.clients[receiver]) == 1, "child-mixed-never-duplicates-live-emitter");
                        Require(ChildCount(fixture, receiver, AudioWire.Open) == 1
                            && ChildCount(fixture, receiver, AudioWire.End) == (firstSite == 4 ? 0 : 1),
                            "child-mixed-latest-source-controls-retirement");
                        List<AudioWire.Frame> frames = fixture.received[receiver];
                        Require((frames[1].EmitterLease == frames[frames.Count - 1].EmitterLease) == (firstSite == 4),
                            "child-mixed-live-reuses-retired-renews-lease");
                    }
                    IDictionary identities = (IDictionary)Get(fixture.host, "authoredAudioEmitterIds");
                    Require(identities.Count == 1, "child-mixed-single-identity");
                    foreach (object identity in identities.Values)
                    {
                        object owner = Member(identity, "owner");
                        Require(ReferenceEquals(Member(owner, "source"), fixture.actor) && (int)Member(owner, "site") == 3,
                            "child-mixed-identity-follows-successful-event");
                        foreach (object delivery in ((IDictionary)Get(fixture.host, "authoredAudioPeers")).Values)
                        {
                            IDictionary tracked = (IDictionary)Member(delivery, "emitters");
                            Require(tracked.Count == 1, "child-mixed-peer-single-live-record");
                            object trackedOwner = Member(tracked[Member(identity, "id")], "owner");
                            Require(ReferenceEquals(Member(trackedOwner, "source"), Member(owner, "source"))
                                && (int)Member(trackedOwner, "site") == (int)Member(owner, "site"),
                                "child-mixed-peer-and-identity-agree");
                        }
                    }
                    foreach (object identity in ((IDictionary)Get(fixture.host, "authoredAudioOwnerIds")).Values)
                        Require(ReferenceEquals(Member(Member(identity, "owner"), "source"), fixture.actor),
                            "child-mixed-owner-identity-follows-successful-event");
                    fixture.host.FixtureRemoveEnemy(10);
                    for (int tick = 0; tick < 4; tick++) ChildExchange(fixture);
                    Require(identities.Count == 0, "child-mixed-owner-retirement-prunes-identity");
                    for (int receiver = 0; receiver < peers; receiver++)
                        Require(LiveEmitters(fixture.clients[receiver]) == 0
                            && ChildCount(fixture, receiver, AudioWire.End) == (firstSite == 4 ? 1 : 2),
                            "child-mixed-owner-retirement-ends-once");
                });
            }
        Test("child-mixed-source-capacity-defers-identity-update", delegate {
            AudioChildFixture fixture = ChildStart(4, 1, false);
            object emitterIdentity = null, ownerIdentity = null;
            foreach (object identity in ((IDictionary)Get(fixture.host, "authoredAudioEmitterIds")).Values)
                emitterIdentity = identity;
            foreach (object identity in ((IDictionary)Get(fixture.host, "authoredAudioOwnerIds")).Values)
                ownerIdentity = identity;
            ulong emitterLease = (ulong)Member(emitterIdentity, "id");
            fixture.host.FixturePeer(1, true);
            fixture.clients[0] = Client();
            Open(fixture.host, fixture.clients[0]);
            object delivery = ((IDictionary)Get(fixture.host, "authoredAudioPeers"))[new EtgMultiplayer.PeerHandle { id = 1 }];
            fixture.streams[0] = (ulong)Member(Member(delivery, "sender"), "Stream");
            fixture.received[0].Clear();
            AIActor release = null;
            for (int index = 0; index < 128; index++)
            {
                AIActor filler = new AIActor();
                filler.gameObject.FixtureAttach(filler);
                filler.emitter = filler.gameObject;
                fixture.host.FixtureEnemy(20 + index, filler, 2);
                AudioPlugin.Instance = fixture.host;
                Play(filler, 3);
                ChildExchange(fixture);
                if (index == 0) release = filler;
            }
            IDictionary tracked = (IDictionary)Member(delivery, "emitters");
            Require(tracked.Count == 128 && !tracked.Contains(emitterLease)
                && ((EtgMultiplayer.AuthoredAudioDeliverySender)Member(delivery, "sender")).CanEnqueue,
                "child-mixed-real-emitter-capacity");
            AudioPlugin.Instance = fixture.host;
            Play(fixture.actor, 3);
            ChildExchange(fixture);
            Require((int)Member(Get(fixture.host, "authoredAudioJournal"), "Count") == 1
                && tracked.Count == 128 && !tracked.Contains(emitterLease), "child-mixed-event-stays-queued-at-capacity");
            foreach (object identity in new[] { emitterIdentity, ownerIdentity })
            {
                object owner = Member(identity, "owner");
                Require(ReferenceEquals(Member(owner, "source"), fixture.listener) && (int)Member(owner, "site") == 4,
                    "child-mixed-rejected-handoff-keeps-previous-source");
            }
            UnityEngine.Object.Destroy(release);
            for (int tick = 0; tick < 8; tick++) ChildExchange(fixture, true);
            Require((int)Member(Get(fixture.host, "authoredAudioJournal"), "Count") == 0
                && tracked.Count == 128 && tracked.Contains(emitterLease) && Inbox(fixture.clients[0]) == 0,
                "child-mixed-capacity-recovery-admits-once");
            foreach (object identity in new[] { emitterIdentity, ownerIdentity })
            {
                object owner = Member(identity, "owner");
                Require(ReferenceEquals(Member(owner, "source"), fixture.actor) && (int)Member(owner, "site") == 3,
                    "child-mixed-successful-handoff-updates-identity");
            }
            UnityEngine.Object.Destroy(fixture.listener);
            for (int tick = 0; tick < 4; tick++) ChildExchange(fixture);
            AudioPlugin.Instance = fixture.host;
            Play(fixture.actor, 3);
            ChildExchange(fixture);
            Require(tracked.Count == 128 && tracked.Contains(emitterLease)
                && LiveEmitters(fixture.clients[0]) == 128
                && (int)Member(Get(fixture.host, "authoredAudioJournal"), "Count") == 0,
                "child-mixed-capacity-recovery-retains-same-live-lease");
        });
    }
}
