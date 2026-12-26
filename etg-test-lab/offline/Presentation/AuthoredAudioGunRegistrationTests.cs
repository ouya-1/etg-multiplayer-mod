using System;
using System.Collections.Generic;
using UnityEngine;
using Wire = EtgMultiplayer.AuthoredAudioDeliveryWire;

namespace EtgMultiplayer
{
    public static class GunRegistrationTests
    {
        private const string Lower = "play_state_volume_lower_01";
        private const string Stop = "stop_state_volume_lower_01";
        private const string Shot = "Play_WPN_gun_shot_01";

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        private sealed class Receiver : AuthoredAudioPlaybackRuntime.IHost
        {
            private readonly AuthoredAudioPlaybackRuntime playback = new AuthoredAudioPlaybackRuntime();
            private readonly AuthoredAudioUplinkLane lane = new AuthoredAudioUplinkLane();
            private readonly GameObject manager = new GameObject("GameManager");
            private ulong sequence;

            internal Receiver(bool client)
            {
                Client = client;
                Inbox = new AuthoredAudioDeliveryInbox { Site7 = new Site7AudioTrace() };
                ulong ack;
                Check(Inbox.ReceiveSequence(Wire.Encode(new Wire.Frame { Kind = Wire.Open, Stream = 7 }, Revision),
                    Revision, out ack), "open stream");
            }

            internal void Send(byte site, byte kind, string name)
            {
                sequence++;
                var frame = new Wire.Frame {
                    Stream = 7, Sequence = sequence, CaptureSequence = sequence, Kind = kind, Site = site,
                    OwnerSlot = 1, OwnerId = 149, Guid = "s1:g149:t1", OwnerLease = 11, EmitterLease = 13, Name = name
                };
                ulong ack;
                Check(Inbox.ReceiveSequence(Wire.Encode(frame, Revision), Revision, out ack) && ack == sequence,
                    "accept " + name);
                Tick();
            }

            internal void Tick()
            {
                if (Client)
                {
                    playback.TickAuthoredAudioPlayback(this);
                    return;
                }
                byte[] packet;
                Wire.Frame frame;
                Check(Inbox.TryBorrowHead(out packet), "uplink head");
                Check(Wire.TryRead(packet, Revision, out frame), "decode uplink");
                bool consumed, held;
                if (playback.ApplyAuthoredAudioUplinkHead(this, lane, 1, frame, packet, out consumed, out held) && consumed)
                    Inbox.Retire(frame.Stream, frame.Sequence);
            }

            internal void Clear()
            {
                if (Client) playback.ClearAuthoredAudioPlayback(this);
                else playback.ClearAuthoredAudioUplinkLane(this, lane);
            }

            public bool Client { get; private set; }
            public bool Current { get { return true; } }
            public byte Revision { get { return 255; } }
            public AuthoredAudioDeliveryInbox Inbox { get; private set; }
            public bool EnsureScope() { return true; }
            public int LocalSlot() { return Client ? 2 : 0; }
            public GameObject Manager() { return manager; }
            public int UplinkTotal() { return lane.emitters.Count + lane.cleanup.Count; }
            public uint ProjectileBinding(int slot) { return 0; }
            public int Disposition(Wire.Frame frame) { return 0; }
            public bool SetSwitch(string state, GameObject target) { return true; }
            public string LiveSwitch(Wire.Frame frame) { return null; }
            public void Mark(GameObject target, bool value) { }
            public void Baseline() { }
            public void BeginNative() { }
            public void EndNative() { }
            public void Log(string message) { }
        }

        public static void Run()
        {
            var failures = new List<string>();
            foreach (bool client in new[] { true, false })
            foreach (string terminal in new[] { "Stop", "End", "Clear" })
            {
                string label = (client ? "downlink " : "uplink ") + terminal;
                var receiver = new Receiver(client);
                AkSoundEngine.Posts.Clear();
                AkSoundEngine.Refused = null;
                receiver.Send(6, Wire.Event, Lower);
                Check(AkSoundEngine.Posts.Count == 1 && AkSoundEngine.Posts[0].Key == Lower
                    && AkSoundEngine.Posts[0].Value == receiver.Manager(), label + " lower on manager");

                receiver.Send(5, Wire.Event, Shot);
                Check(receiver.Inbox.Count == 1 && AkSoundEngine.Refused != null && AkSoundEngine.Refused.Destroyed
                    && AkSoundEngine.Posts.Count == 1, label + " rejected registration leaves shot pending");
                if (terminal == "Clear") receiver.Clear();
                else
                {
                    receiver.Tick();
                    Check(receiver.Inbox.Count == 0 && AkSoundEngine.Posts.Count == 2 && AkSoundEngine.Posts[1].Key == Shot
                        && AkSoundEngine.Posts[1].Value == AkSoundEngine.Registered, label + " retry shot once");
                    if (terminal == "Stop") receiver.Send(6, Wire.Event, Stop);
                    else receiver.Send(5, Wire.End, Shot);
                }
                int expected = terminal == "Clear" ? 2 : 3;
                bool restored = AkSoundEngine.Posts.Count == expected && AkSoundEngine.Posts[expected - 1].Key == Stop
                    && AkSoundEngine.Posts[expected - 1].Value == receiver.Manager();
                receiver.Clear();
                if (!restored || AkSoundEngine.Posts.Count != expected) failures.Add(label);
                Check(AkSoundEngine.Registered == null, label + " release gun emitter");
            }
            Check(failures.Count == 0, "Expected exactly one manager Stop at " + string.Join(", ", failures));
            Console.WriteLine("PASS gun registration retry: downlink and uplink Stop, End, Clear");
        }
    }

    internal static class WireProtocol { internal const uint Magic = 0x4D475445; internal const int MaxInnerPayload = 1164; }
    internal static class KickableKickAudio { internal sealed class KickAudioState { } }
}

// Only the first spatial registration fails. GameManager events need no spatial registration.
internal enum AKRESULT { AK_Success, AK_Fail }
internal static class AkSoundEngine
{
    internal static readonly List<KeyValuePair<string, GameObject>> Posts = new List<KeyValuePair<string, GameObject>>();
    internal static GameObject Refused, Registered;
    internal static AKRESULT RegisterGameObj(GameObject target)
    {
        if (Refused == null)
        {
            Refused = target;
            return AKRESULT.AK_Fail;
        }
        Registered = target;
        return AKRESULT.AK_Success;
    }
    internal static AKRESULT UnregisterGameObj(GameObject target)
    {
        if (Registered == target) Registered = null;
        return AKRESULT.AK_Success;
    }
    internal static uint PostEvent(string name, GameObject target)
    {
        Posts.Add(new KeyValuePair<string, GameObject>(name, target));
        return (uint)Posts.Count;
    }
    internal static AKRESULT SetObjectPosition(GameObject target, params float[] position) { return AKRESULT.AK_Success; }
    internal static AKRESULT SetSwitch(string group, string state, GameObject target) { return AKRESULT.AK_Success; }
    internal static void StopPlayingID(uint id) { }
    internal static void StopAll(GameObject target) { }
}

namespace UnityEngine
{
    internal static class Object { internal static void Destroy(GameObject target, float delay = 0) { target.Destroyed = true; } }
    internal sealed class GameObject
    {
        internal string name;
        internal bool Destroyed;
        internal readonly Transform transform = new Transform();
        internal GameObject(string value) { name = value; }
        internal void AddComponent<T>() { }
    }
    internal sealed class Transform { internal Vector3 position; }
    internal struct Vector3 { internal Vector3(float x, float y, float z) { } }
    internal static class Time { internal static float unscaledTime { get { return 1f; } } internal const int frameCount = 1; }
}
internal sealed class AkGameObj { }
internal sealed class AIActor { internal string EnemySwitchState { get; set; } }
internal static class EnemyDatabase { internal static AIActor GetOrLoadByGuid(string guid) { return null; } }
internal sealed class GameManager
{
    internal static GameManager Instance { get; set; }
    internal static bool HasInstance { get { return Instance != null; } }
    internal GameManager PrimaryPlayer { get; set; }
    internal GameObject gameObject { get; set; }
}
