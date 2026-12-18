using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using AudioPlugin = EtgMultiplayer.EtgMultiplayerPlugin;
using AudioWire = EtgMultiplayer.AuthoredAudioDeliveryWire;

public static partial class AudioCaptureTests
{
    private static byte[] PlaybackPacket(out EtgMultiplayer.EtgMultiplayerPlugin h,
        out EtgMultiplayer.EtgMultiplayerPlugin c)
    {
        byte[] packet = EventPacket(out h, out c);
        AkSoundEngine.ResetPlaybackFixture();
        return packet;
    }
    private static byte[] EnemySwitchPacket(string eventName, string state, byte site, byte kind,
        out EtgMultiplayer.EtgMultiplayerPlugin host, out EtgMultiplayer.EtgMultiplayerPlugin client)
    {
        byte[] packet = PlaybackPacket(out host, out client);
        EnemyDatabase.Prefabs.Clear();
        EnemyDatabase.lookupCalls = 0;
        if (state != null) EnemyDatabase.Prefabs.Add("resource_10", new AIActor { EnemySwitchState = state });
        EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame;
        Require(EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(packet, packet[7], out frame));
        frame.Name = eventName;
        frame.Site = site;
        frame.Kind = kind;
        if (site >= 5)
        {
            frame.OwnerSlot = 2;
            frame.OwnerId = 15;
            frame.Guid = "s2:g15:t1";
        }
        return EtgMultiplayer.AuthoredAudioDeliveryWire.Encode(frame, packet[7]);
    }
    private static AudioWire.Frame ReadPlaybackFrame(byte[] packet)
    {
        AudioWire.Frame frame;
        Require(AudioWire.TryRead(packet, packet[7], out frame));
        return frame;
    }

    private static void PlayWireFrame(AudioPlugin client, AudioWire.Frame frame, float now)
    {
        Feed(client, AudioWire.Encode(frame, EtgMultiplayer.AudioFixtureProtocol.Revision));
        Pump(client, now);
    }

    private static AudioWire.Frame NextEnemyPlaybackLease(AudioWire.Frame frame, ushort ownerId, string guid)
    {
        frame.Kind = AudioWire.Event;
        frame.Sequence++;
        frame.CaptureSequence++;
        frame.OwnerLease++;
        frame.EmitterLease++;
        frame.OwnerId = ownerId;
        frame.Guid = guid;
        return frame;
    }

    private static void RunBatchA2PlaybackCases()
    {
        Test("batch-a2-playback-live-switch-and-guid-fallback", delegate {
            AudioPlugin host, client;
            AudioWire.Frame frame = ReadPlaybackFrame(EnemySwitchPacket("Play_ENM_hurt", "PrefabSwitch", 3,
                AudioWire.Event, out host, out client));
            var liveActor = new AIActor { EnemySwitchState = "LiveSwitch" };
            client.FixtureEnemy(frame.OwnerId, liveActor, 2, frame.Guid);
            PlayWireFrame(client, frame, 2);
            Require(EnemyDatabase.lookupCalls == 0 && AkSoundEngine.FixtureEnemySwitch(AkSoundEngine.lastEmitter) == "LiveSwitch",
                "matching-live-owner-avoids-prefab-lookup");

            client.FixtureEnemy(frame.OwnerId, liveActor, 3, frame.Guid);
            frame.Sequence++;
            PlayWireFrame(client, frame, 3);
            Require(EnemyDatabase.lookupCalls == 1 && AkSoundEngine.FixtureEnemySwitch(AkSoundEngine.lastEmitter) == "PrefabSwitch",
                "wrong-floor-owner-uses-prefab-guid");

            client.FixtureEnemy(frame.OwnerId, liveActor, 2, "different-guid");
            frame.Sequence++;
            PlayWireFrame(client, frame, 4);
            Require(EnemyDatabase.lookupCalls == 1 && AkSoundEngine.FixtureEnemySwitch(AkSoundEngine.lastEmitter) == "PrefabSwitch",
                "wrong-guid-owner-uses-cached-prefab");

            frame = NextEnemyPlaybackLease(frame, 11, frame.Guid);
            PlayWireFrame(client, frame, 5);
            Require(EnemyDatabase.lookupCalls == 1 && AkSoundEngine.FixtureEnemySwitch(AkSoundEngine.lastEmitter) == "PrefabSwitch",
                "another-owner-and-emitter-share-the-guid-cache");

            client.FixtureEnemy(frame.OwnerId, liveActor, 2, frame.Guid);
            frame.Sequence++;
            PlayWireFrame(client, frame, 6);
            Require(EnemyDatabase.lookupCalls == 1 && AkSoundEngine.FixtureEnemySwitch(AkSoundEngine.lastEmitter) == "LiveSwitch"
                && AkSoundEngine.calls == 5 && Inbox(client) == 0, "live-owner-takes-precedence-over-cached-guid");
        });
        Test("batch-a2-playback-reused-emitter-stops-unregisters-and-rebinds-without-stale-switch", delegate {
            AudioPlugin host, client;
            AudioWire.Frame frame = ReadPlaybackFrame(EnemySwitchPacket("Play_ENM_death", "FirstSwitch", 3,
                AudioWire.Event, out host, out client));
            PlayWireFrame(client, frame, 2);
            GameObject firstEmitter = AkSoundEngine.lastEmitter;
            Require(AkSoundEngine.FixtureEnemySwitch(firstEmitter) == "FirstSwitch", "first-emitter-has-a-switch-to-clear");

            var operations = new List<string>();
            AkSoundEngine.onStop = delegate { operations.Add("stop"); };
            AkSoundEngine.onUnregister = delegate { operations.Add("unregister"); };
            AkSoundEngine.onRegister = delegate { operations.Add("register"); };
            AkSoundEngine.onPosition = delegate { operations.Add("position"); };
            string switchAtPost = "unobserved";
            AkSoundEngine.during = delegate {
                operations.Add("post");
                switchAtPost = AkSoundEngine.FixtureEnemySwitch(AkSoundEngine.lastEmitter);
            };

            frame.Kind = AudioWire.End;
            frame.Sequence++;
            PlayWireFrame(client, frame, 3);
            Require(firstEmitter != null && LiveEmitters(client) == 0
                && string.Join(",", operations) == "stop,unregister", "retired-emitter-is-stopped-and-unregistered-before-reuse");
            frame = NextEnemyPlaybackLease(frame, 11, "missing-prefab-guid");
            frame.X = 13f;
            frame.Y = -3f;
            PlayWireFrame(client, frame, 4);
            Require(ReferenceEquals(firstEmitter, AkSoundEngine.lastEmitter) && LiveEmitters(client) == 1
                && string.Join(",", operations) == "stop,unregister,register,position,post",
                "same-object-is-registered-and-positioned-for-the-new-lease");
            Require(switchAtPost == null && AkSoundEngine.switches.Count == 1 && EnemyDatabase.lookupCalls == 2
                && AkSoundEngine.positions[1][0] == 13f && AkSoundEngine.positions[1][2] == -3f,
                "missing-new-switch-does-not-inherit-the-retired-lease-switch");

            Invoke(client, "StopClientAuthoredAudioForEnemy", (ushort)10, "Stop_retired_owner", null);
            Require(AkSoundEngine.stopped.Count == 1 && AkSoundEngine.calls == 2,
                "cancel-for-retired-owner-cannot-stop-reused-emitter");
            Invoke(client, "StopClientAuthoredAudioForEnemy", (ushort)11, "Stop_current_owner", null);
            Require(AkSoundEngine.stopped.Count == 2 && ReferenceEquals(AkSoundEngine.stopped[1], firstEmitter)
                && AkSoundEngine.lastName == "Stop_ENM_attack_cancel_01", "cancel-follows-rebound-owner");
        });
        Test("batch-a2-playback-unregister-refusal-keeps-emitter-out-of-pool", delegate {
            AudioPlugin host, client;
            AudioWire.Frame frame = ReadPlaybackFrame(EnemySwitchPacket("Play_ENM_hurt", "FirstSwitch", 3,
                AudioWire.Event, out host, out client));
            PlayWireFrame(client, frame, 2);
            GameObject retiringEmitter = AkSoundEngine.lastEmitter;
            AkSoundEngine.unregisterResult = AKRESULT.AK_Fail;
            frame.Kind = AudioWire.End;
            frame.Sequence++;
            PlayWireFrame(client, frame, 3);
            Require(AkSoundEngine.stopped.Count == 1 && AkSoundEngine.unregistered.Count == 1
                && AkSoundEngine.FixtureEnemySwitch(retiringEmitter) == "FirstSwitch", "failed-unregister-keeps-native-state");

            frame = NextEnemyPlaybackLease(frame, 11, "resource_11");
            PlayWireFrame(client, frame, 4);
            Require(!ReferenceEquals(retiringEmitter, AkSoundEngine.lastEmitter)
                && AkSoundEngine.stopped.Count == 1 && LiveEmitters(client) == 1, "pending-cleanup-cannot-be-rented-or-restopped");

            AkSoundEngine.unregisterResult = AKRESULT.AK_Success;
            Pump(client, 5);
            frame = NextEnemyPlaybackLease(frame, 12, "resource_12");
            PlayWireFrame(client, frame, 6);
            Require(ReferenceEquals(retiringEmitter, AkSoundEngine.lastEmitter) && AkSoundEngine.FixtureEnemySwitch(retiringEmitter) == null
                && AkSoundEngine.stopped.Count == 1 && LiveEmitters(client) == 2, "successful-retry-allows-clean-reuse");
        });
        Test("batch-a2-playback-stream-rebind-clears-idle-emitters-and-guid-cache", delegate {
            AudioPlugin host, client;
            AudioWire.Frame frame = ReadPlaybackFrame(EnemySwitchPacket("Play_ENM_hurt", "FirstSwitch", 3,
                AudioWire.Event, out host, out client));
            PlayWireFrame(client, frame, 2);
            GameObject retiringEmitter = AkSoundEngine.lastEmitter;
            frame.Kind = AudioWire.End;
            frame.Sequence++;
            PlayWireFrame(client, frame, 3);
            Require(retiringEmitter != null && LiveEmitters(client) == 0, "old-stream-has-an-idle-object");

            frame.Stream++;
            PlayWireFrame(client, new AudioWire.Frame { Kind = AudioWire.Open, Stream = frame.Stream }, 4);
            Require(retiringEmitter == null && AkSoundEngine.stopped.Count == 1 && AkSoundEngine.unregistered.Count == 1,
                "new-stream-destroys-idle-object-without-native-cleanup-again");
            EnemyDatabase.Prefabs[frame.Guid].EnemySwitchState = "NewStreamSwitch";
            frame.Kind = AudioWire.Event;
            frame.Sequence = 1;
            PlayWireFrame(client, frame, 5);
            Require(EnemyDatabase.lookupCalls == 2 && AkSoundEngine.FixtureEnemySwitch(AkSoundEngine.lastEmitter) == "NewStreamSwitch"
                && !ReferenceEquals(retiringEmitter, AkSoundEngine.lastEmitter) && Inbox(client) == 0,
                "new-stream-loads-current-switch-and-creates-fresh-object");
        });
        Test("batch-a2-playback-reentrant-cancel-keeps-end-queued-until-native-stops-return", delegate {
            AudioPlugin host, client;
            AudioWire.Frame frame = ReadPlaybackFrame(EnemySwitchPacket("Play_ENM_hurt", "FirstSwitch", 3,
                AudioWire.Event, out host, out client));
            PlayWireFrame(client, frame, 2);
            GameObject activeEmitter = AkSoundEngine.lastEmitter;
            frame.Kind = AudioWire.End;
            frame.Sequence++;
            Feed(client, AudioWire.Encode(frame, EtgMultiplayer.AudioFixtureProtocol.Revision));
            int queuedDuringCancel = -1;
            AkSoundEngine.during = delegate {
                if (AkSoundEngine.lastName != "Stop_owner") return;
                Pump(client, 3);
                queuedDuringCancel = Inbox(client);
            };
            Invoke(client, "StopClientAuthoredAudioForEnemy", frame.OwnerId, "Stop_owner", null);
            AkSoundEngine.during = null;
            Require(queuedDuringCancel == 1 && AkSoundEngine.unregistered.Count == 0
                && AkSoundEngine.stopped.Count == 1 && ReferenceEquals(AkSoundEngine.stopped[0], activeEmitter),
                "native-cancel-cannot-reenter-end-and-return-its-active-object");
            Pump(client, 4);
            Require(Inbox(client) == 0 && LiveEmitters(client) == 0 && AkSoundEngine.unregistered.Count == 1,
                "normal-tick-retires-cancelled-emitter");
        });
    }

    private static void RunPlaybackCases()
    {
        RunBatchA2PlaybackCases();
        foreach (string eventName in new[] { "Play_ENM_hurt", "Play_ENM_death", "Play_ENM_Hurt", "Play_ENM_Death" })
        {
            string namedEvent = eventName;
            Test("playback-enemy-switch-before-" + namedEvent, delegate {
                EtgMultiplayer.EtgMultiplayerPlugin host, client;
                byte[] packet = EnemySwitchPacket(namedEvent, "Powder_Skull", 3, 1, out host, out client);
                AkSoundEngine.during = delegate {
                    Require(AkSoundEngine.lastSwitchGroup == "CHR_Enemy"
                        && AkSoundEngine.lastSwitchState == "Powder_Skull"
                        && object.ReferenceEquals(AkSoundEngine.switches[0], AkSoundEngine.lastEmitter));
                };
                Feed(client, packet); Pump(client, 2); AkSoundEngine.during = null;
                Require(AkSoundEngine.calls == 1 && Inbox(client) == 0 && EnemyDatabase.lookupCalls == 1);
                Require(AkSoundEngine.switches.Count == 1 && AkSoundEngine.lastName == namedEvent);
                Require(object.ReferenceEquals(AkSoundEngine.registered[0], AkSoundEngine.lastEmitter));
            });
        }
        foreach (byte site in new byte[] { 1, 2, 4 })
        {
            byte enemySite = site;
            Test("playback-enemy-switch-site-" + enemySite, delegate {
                EtgMultiplayer.EtgMultiplayerPlugin host, client;
                byte[] packet = EnemySwitchPacket("Play_ENM_death", "BulletGal", enemySite, 1, out host, out client);
                Feed(client, packet); Pump(client, 2);
                Require(AkSoundEngine.calls == 1 && AkSoundEngine.lastSwitchState == "BulletGal"
                    && EnemyDatabase.lookupCalls == 1 && Inbox(client) == 0);
            });
        }
        foreach (string state in new[] { null, "" })
        {
            string missingState = state;
            Test("playback-enemy-switch-missing-" + (missingState == null ? "prefab" : "state"), delegate {
                EtgMultiplayer.EtgMultiplayerPlugin host, client;
                byte[] packet = EnemySwitchPacket("Play_ENM_death", missingState, 3, 1, out host, out client);
                Feed(client, packet); Pump(client, 2);
                Require(AkSoundEngine.calls == 1 && AkSoundEngine.switches.Count == 0
                    && EnemyDatabase.lookupCalls == 1 && Inbox(client) == 0);
            });
        }
        Test("playback-enemy-switch-other-event-keeps-native-path", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin host, client;
            byte[] packet = EnemySwitchPacket("Play_ENM_deathray_shot_01", "BulletGal", 3, 1, out host, out client);
            Feed(client, packet); Pump(client, 2);
            Require(AkSoundEngine.calls == 1 && AkSoundEngine.switches.Count == 0
                && EnemyDatabase.lookupCalls == 0 && Inbox(client) == 0);
        });
        foreach (byte kind in new byte[] { 3, 4 })
        {
            byte lifecycleKind = kind;
            Test("playback-enemy-switch-lifecycle-" + lifecycleKind + "-does-not-lookup", delegate {
                EtgMultiplayer.EtgMultiplayerPlugin host, client;
                byte[] packet = EnemySwitchPacket("Play_ENM_death", "BulletGal", 3, lifecycleKind, out host, out client);
                Feed(client, packet); Pump(client, 2);
                Require(AkSoundEngine.calls == 0 && AkSoundEngine.switches.Count == 0
                    && EnemyDatabase.lookupCalls == 0 && Inbox(client) == 0);
            });
        }
        foreach (byte site in new byte[] { 5, 6 })
        {
            byte playerSite = site;
            Test("playback-enemy-switch-player-site-" + playerSite + "-does-not-lookup", delegate {
                EtgMultiplayer.EtgMultiplayerPlugin host, client;
                byte[] packet = EnemySwitchPacket("Play_ENM_death", "BulletGal", playerSite, 1, out host, out client);
                Feed(client, packet); Pump(client, 2);
                Require(AkSoundEngine.switches.Count == 0 && EnemyDatabase.lookupCalls == 0);
            });
        }
        Test("playback-enemy-switch-refusal-keeps-head-unposted", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin host, client;
            byte[] packet = EnemySwitchPacket("Play_ENM_death", "Powder_Skull", 3, 1, out host, out client);
            AkSoundEngine.switchResult = AKRESULT.AK_Fail;
            Feed(client, packet); Pump(client, 2);
            Require(AkSoundEngine.calls == 0 && Inbox(client) == 1 && AkSoundEngine.switches.Count == 1);
            AkSoundEngine.switchResult = AKRESULT.AK_Success; Pump(client, 3);
            Require(AkSoundEngine.calls == 1 && Inbox(client) == 0 && AkSoundEngine.switches.Count == 2);
        });
        Test("playback-enemy-switch-duplicate-does-not-repeat", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin host, client;
            byte[] packet = EnemySwitchPacket("Play_ENM_death", "Powder_Skull", 3, 1, out host, out client);
            Feed(client, packet); Pump(client, 2); Feed(client, packet); Pump(client, 3);
            Require(AkSoundEngine.calls == 1 && AkSoundEngine.switches.Count == 1
                && EnemyDatabase.lookupCalls == 1 && Inbox(client) == 0);
        });
        Test("playback-enemy-switch-next-event-reuses-emitter", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin host, client;
            byte[] packet = EnemySwitchPacket("Play_ENM_death", "Powder_Skull", 3, 1, out host, out client);
            Feed(client, packet); Pump(client, 2); var emitter = AkSoundEngine.lastEmitter;
            Feed(client, Changed(packet, 24, BitConverter.GetBytes(2UL))); Pump(client, 3);
            Require(AkSoundEngine.calls == 2 && AkSoundEngine.switches.Count == 2
                && object.ReferenceEquals(emitter, AkSoundEngine.switches[1])
                && object.ReferenceEquals(emitter, AkSoundEngine.lastEmitter) && Inbox(client) == 0);
        });
        Test("playback-live-client-tick-consumes-without-replaying-ai", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Require(AkSoundEngine.calls == 0 && Inbox(c) == 1);
            Pump(c, 2); Require(AkSoundEngine.calls == 1 && Inbox(c) == 0);
            Require(AkSoundEngine.lastName == "tag_audio" && AkSoundEngine.registered.Count == 1);
            Require(AkSoundEngine.lastEmitter.FixtureComponentCount == 0 && c.enableCalls == 0);
        });
        Test("playback-retired-exact-duplicate-acks-without-replay", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2); Feed(c, packet); Pump(c, 3);
            Require(AkSoundEngine.calls == 1 && Inbox(c) == 0 && c.fixtureSent.Count == 2);
        });
        Test("playback-retired-conflict-is-not-acknowledged", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2);
            Feed(c, Changed(packet, 68, BitConverter.GetBytes(99f))); Pump(c, 3);
            Require(AkSoundEngine.calls == 1 && c.fixtureSent.Count == 1 && Inbox(c) == 0);
        });
        Test("playback-sender-retains-span-for-old-lost-ack", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2);
            object sender = Sender(h);
            for (ulong i = 2; i <= 64; i++) {
                var next = Changed(packet, 24, BitConverter.GetBytes(i));
                Require((bool)CoreCall(sender, "Enqueue", next));
                CoreCall(sender, "Sent", i, 3f, true); Feed(c, next); Pump(c, 3);
                Ack(h, c.fixtureSent[c.fixtureSent.Count - 1], 1);
            }
            Require(Outbox(h, 1) == 1 && AkSoundEngine.calls == 64);
            Require(!(bool)CoreCall(sender, "Enqueue", Changed(packet, 24, BitConverter.GetBytes(65UL))));
            Feed(c, packet); Ack(h, c.fixtureSent[c.fixtureSent.Count - 1], 1);
            Require(Outbox(h, 1) == 0 && AkSoundEngine.calls == 64);
            Require((bool)CoreCall(sender, "Enqueue", Changed(packet, 24, BitConverter.GetBytes(65UL))));
        });
        Test("playback-progresses-beyond-original-inbox-capacity", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            for (ulong i = 1; i <= 1100; i++) {
                Feed(c, Changed(packet, 24, BitConverter.GetBytes(i))); Pump(c, 2);
            }
            Require(AkSoundEngine.calls == 1100 && Inbox(c) == 0);
            Require((int)Member(Get(c, "authoredAudioInbox"), "RetiredCount") == 64);
            int acks = c.fixtureSent.Count;
            Feed(c, packet); Pump(c, 3);
            Require(AkSoundEngine.calls == 1100 && c.fixtureSent.Count == acks);
        });
        Test("playback-immutable-peek-and-exact-head-retirement", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Feed(c, Changed(packet, 24, BitConverter.GetBytes(2UL)));
            object inbox = Get(c, "authoredAudioInbox"); object[] peek = { null };
            Require((bool)CoreCall(inbox, "TryPeek", peek));
            ((byte[])peek[0])[68] ^= 1;
            ulong stream = BitConverter.ToUInt64(packet, 16);
            Require(!(bool)CoreCall(inbox, "Retire", stream + 1, 1UL));
            Require(!(bool)CoreCall(inbox, "Retire", stream, 2UL));
            Pump(c, 2); Require(AkSoundEngine.calls == 2 && AkSoundEngine.positions[0][0] == 0);
        });
        Test("playback-native-exception-is-indeterminate-not-replayed", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet);
            AkSoundEngine.during = delegate { throw new InvalidOperationException("uncertain native post"); };
            Pump(c, 2); AkSoundEngine.during = null; Feed(c, packet); Pump(c, 3);
            Require(AkSoundEngine.calls == 1 && Inbox(c) == 0);
            Require((long)Get(c, "authoredAudioPlaybackFailures") == 1);
        });
        Test("playback-zero-playing-id-control-is-not-retried", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            AkSoundEngine.result = 0; Feed(c, packet); Pump(c, 2); Feed(c, packet); Pump(c, 3);
            Require(AkSoundEngine.calls == 1 && Inbox(c) == 0);
        });
        Test("playback-native-reentrant-tick-does-not-duplicate-or-reorder", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Feed(c, Changed(packet, 24, BitConverter.GetBytes(2UL)));
            AkSoundEngine.during = delegate { Pump(c, 2); Require(AkSoundEngine.calls <= 2); };
            Pump(c, 2); AkSoundEngine.during = null;
            Require(AkSoundEngine.calls == 2 && Inbox(c) == 0);
        });
        foreach (string stage in new[] { "register", "position", "post" }) {
            string boundary = stage;
            Test("playback-floor-change-during-" + boundary + "-cannot-leak-emitter", delegate {
                EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
                Feed(c, packet);
                Action change = delegate { Set(c, "myFloor", 3); Pump(c, 2); };
                if (boundary == "register") AkSoundEngine.onRegister = change;
                else if (boundary == "position") AkSoundEngine.onPosition = change;
                else AkSoundEngine.during = change;
                Pump(c, 2);
                AkSoundEngine.onRegister = AkSoundEngine.onPosition = AkSoundEngine.during = null;
                Require(Inbox(c) == 0 && AkSoundEngine.calls == (boundary == "post" ? 1 : 0));
                Require(AkSoundEngine.registered.Count == 1 && AkSoundEngine.unregistered.Count == 1);
                Require(AkSoundEngine.registered[0] == null);
            });
        }
        Test("playback-register-failure-preserves-head-for-retry", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            AkSoundEngine.registerResult = AKRESULT.AK_Fail;
            Feed(c, packet); Pump(c, 2); Require(Inbox(c) == 1 && AkSoundEngine.calls == 0);
            AkSoundEngine.registerResult = AKRESULT.AK_Success; Pump(c, 3);
            Require(Inbox(c) == 0 && AkSoundEngine.calls == 1);
        });
        Test("playback-position-failure-preserves-head-for-retry", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            AkSoundEngine.positionResult = AKRESULT.AK_Fail;
            Feed(c, packet); Pump(c, 2); Require(Inbox(c) == 1 && AkSoundEngine.calls == 0);
            AkSoundEngine.positionResult = AKRESULT.AK_Success; Pump(c, 3);
            Require(Inbox(c) == 0 && AkSoundEngine.calls == 1 && AkSoundEngine.registered.Count == 1);
        });
        Test("playback-same-emitter-lease-reuses-identity-and-updates-position", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2); var emitter = AkSoundEngine.lastEmitter;
            byte[] next = Changed(Changed(packet, 24, BitConverter.GetBytes(2UL)), 72, BitConverter.GetBytes(-5f));
            Feed(c, next); Pump(c, 3);
            Require(AkSoundEngine.calls == 2 && object.ReferenceEquals(emitter, AkSoundEngine.lastEmitter));
            Require(AkSoundEngine.registered.Count == 1 && AkSoundEngine.positions[1][1] == -5
                && AkSoundEngine.positions[1][2] == -5);
        });
        Test("playback-distinct-emitter-leases-never-share-native-object", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2); var first = AkSoundEngine.lastEmitter;
            Feed(c, Changed(Changed(packet, 24, BitConverter.GetBytes(2UL)), 48, BitConverter.GetBytes(99UL)));
            Pump(c, 3);
            Require(AkSoundEngine.calls == 2 && !object.ReferenceEquals(first, AkSoundEngine.lastEmitter));
        });
        Test("playback-conflicting-emitter-owner-does-not-post", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2);
            Feed(c, Changed(Changed(packet, 24, BitConverter.GetBytes(2UL)), 40, BitConverter.GetBytes(99UL)));
            Pump(c, 3); Require(AkSoundEngine.calls == 1 && Inbox(c) == 1);
        });
        Test("playback-budget-is-thirty-two-per-tick", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            for (ulong i = 1; i <= 40; i++) Feed(c, Changed(packet, 24, BitConverter.GetBytes(i)));
            Pump(c, 2); Require(AkSoundEngine.calls == 32 && Inbox(c) == 8);
            Pump(c, 2); Require(AkSoundEngine.calls == 40 && Inbox(c) == 0);
        });
        Test("playback-emitter-capacity-backpressures-without-evicting-sounds", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            for (ulong i = 1; i <= 129; i++) {
                Feed(c, Changed(Changed(packet, 24, BitConverter.GetBytes(i)), 48, BitConverter.GetBytes(i)));
                Pump(c, 2);
            }
            Require(AkSoundEngine.calls == 128 && Inbox(c) == 1 && AkSoundEngine.stopped.Count == 0);
        });
        foreach (string change in new[] { "wire", "epoch", "floor", "role", "host", "clear", "stream" }) {
            string kind = change;
            Test("playback-owned-emitter-cleanup-" + kind, delegate {
                EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
                Feed(c, packet); Pump(c, 2); Require(AkSoundEngine.calls == 1);
                var emitter = AkSoundEngine.lastEmitter;
                if (kind == "wire") Set(c, "wireSessionId", Guid.NewGuid());
                if (kind == "epoch") Set(c, "sessionEpoch", 9u);
                if (kind == "floor") Set(c, "myFloor", 3);
                if (kind == "role") { Set(c, "IsClient", false); Set(c, "hosting", true); }
                if (kind == "host") Set(c, "manualPeer", new EtgMultiplayer.PeerHandle { id = 8 });
                if (kind == "clear") Invoke(c, "ClearAuthoredAudioTransport");
                if (kind == "stream") {
                    byte[] open = new byte[32]; Buffer.BlockCopy(packet, 0, open, 0, 32);
                    open[8] = 0; Buffer.BlockCopy(BitConverter.GetBytes(0UL), 0, open, 24, 8);
                    Feed(c, Changed(open, 16, BitConverter.GetBytes(BitConverter.ToUInt64(packet, 16) + 1)));
                }
                Pump(c, 3);
                Require(AkSoundEngine.stopped.Count == 1 && object.ReferenceEquals(AkSoundEngine.stopped[0], emitter));
                Require(AkSoundEngine.unregistered.Count == 1 && emitter == null);
            });
        }
        Test("playback-failed-cleanup-retains-owned-object-for-retry", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2); var emitter = AkSoundEngine.lastEmitter;
            AkSoundEngine.unregisterResult = AKRESULT.AK_Fail;
            Invoke(c, "ClearAuthoredAudioTransport");
            Require(emitter != null);
            AkSoundEngine.unregisterResult = AKRESULT.AK_Success; Pump(c, 3);
            Require(emitter == null && AkSoundEngine.calls == 1);
        });
        foreach (string stage in new[] { "register", "position", "post" }) {
            string boundary = stage;
            Test("playback-instance-replaced-during-" + boundary + "-cleans-old-owner", delegate {
                EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
                Feed(c, packet);
                Action change = delegate { EtgMultiplayer.EtgMultiplayerPlugin.Instance = null; };
                if (boundary == "register") AkSoundEngine.onRegister = change;
                else if (boundary == "position") AkSoundEngine.onPosition = change;
                else AkSoundEngine.during = change;
                Pump(c, 2);
                AkSoundEngine.onRegister = AkSoundEngine.onPosition = AkSoundEngine.during = null;
                Require(AkSoundEngine.calls == (boundary == "post" ? 1 : 0));
                Require(Inbox(c) == 0 && AkSoundEngine.registered[0] == null
                    && AkSoundEngine.unregistered.Count == 1);
            });
        }
        Test("playback-stream-cleanup-scope-change-cannot-send-stale-ack", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2); int acks = c.fixtureSent.Count;
            AkSoundEngine.onStop = delegate { Set(c, "myFloor", 3); };
            byte[] open = new byte[32]; Buffer.BlockCopy(packet, 0, open, 0, 32);
            open[8] = 0; Buffer.BlockCopy(BitConverter.GetBytes(0UL), 0, open, 24, 8);
            Feed(c, Changed(open, 16, BitConverter.GetBytes(BitConverter.ToUInt64(packet, 16) + 1)));
            AkSoundEngine.onStop = null;
            Require(c.fixtureSent.Count == acks && Inbox(c) == 0);
        });
        Test("playback-register-exception-keeps-head-and-cleans-uncertain-registration", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet);
            AkSoundEngine.onRegister = delegate { throw new InvalidOperationException("uncertain registration"); };
            Pump(c, 2); AkSoundEngine.onRegister = null;
            Require(Inbox(c) == 1 && AkSoundEngine.calls == 0 && AkSoundEngine.registered[0] == null);
            Require(AkSoundEngine.stopped.Count == 0 && AkSoundEngine.unregistered.Count == 1);
            Pump(c, 3); Require(Inbox(c) == 0 && AkSoundEngine.calls == 1);
        });
        Test("playback-cleanup-stop-exception-does-not-destroy-or-unregister-early", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2); var emitter = AkSoundEngine.lastEmitter;
            AkSoundEngine.onStop = delegate { throw new InvalidOperationException("uncertain stop"); };
            Invoke(c, "ClearAuthoredAudioTransport");
            Require(emitter != null && AkSoundEngine.unregistered.Count == 0);
            AkSoundEngine.onStop = null; Pump(c, 3);
            Require(emitter == null && AkSoundEngine.stopped.Count == 2 && AkSoundEngine.unregistered.Count == 1);
        });
        Test("playback-cleanup-reentrant-unregister-does-not-repeat-native-call", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, packet); Pump(c, 2); var emitter = AkSoundEngine.lastEmitter;
            AkSoundEngine.onUnregister = delegate { Invoke(c, "ClearAuthoredAudioTransport"); Pump(c, 3); };
            Invoke(c, "ClearAuthoredAudioTransport"); AkSoundEngine.onUnregister = null;
            Require(emitter == null && AkSoundEngine.stopped.Count == 1 && AkSoundEngine.unregistered.Count == 1);
        });
    }
}
