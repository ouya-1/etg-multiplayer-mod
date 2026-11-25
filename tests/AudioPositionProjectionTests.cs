using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        { x = horizontal; y = vertical; z = depth; }
    }
    public class Transform { public Vector3 position; }
    public class GameObject { public readonly Transform transform = new Transform(); }
}

public enum AKRESULT { AK_Fail, AK_Success }
public static class AkSoundEngine
{
    internal static bool RefusePosition;
    internal static int Positions, Posts;
    internal static Vector3 Position, Forward, Up;
    internal static string EventName;
    internal static GameObject Emitter;
    internal static AKRESULT SetObjectPosition(GameObject emitter, float x, float y, float z,
        float forwardX, float forwardY, float forwardZ, float upX, float upY, float upZ)
    {
        Positions++;
        Emitter = emitter;
        Position = new Vector3(x, y, z);
        Forward = new Vector3(forwardX, forwardY, forwardZ);
        Up = new Vector3(upX, upY, upZ);
        return RefusePosition ? AKRESULT.AK_Fail : AKRESULT.AK_Success;
    }
    internal static uint PostEvent(string eventName, GameObject emitter)
    { Posts++; EventName = eventName; Emitter = emitter; return 1; }
    internal static void Reset()
    { RefusePosition = false; Positions = Posts = 0; EventName = null; Emitter = null; }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1100;
    }

    public partial class EtgMultiplayerPlugin
    {
        private struct PlayerImpactPlayback { internal float x, y, z; internal string token; }
        private sealed class Peer { internal bool hasPos; internal Vector3 netPos; }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, uint> kickableKickAudioSeen = new Dictionary<int, uint>();
        private readonly GameObject emitter = new GameObject();
        private int playerImpactNativePlaybackDepth;
        private long playerImpactEmitterPoolExhausted;
        private long kickableKickAudioReceived, kickableKickAudioDuplicate, kickableKickAudioMissingEmitter;
        private long kickableKickAudioReplayFailed, kickableKickAudioReplayed;
        private GameObject PlayerImpactNextEmitter() { return emitter; }
        private GameObject KickableKickAudioEmitter() { return emitter; }
        private void KickableKickAudioLog(string message) { }
        private static int checks, failures;

        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + label);
        }

        private static bool Same(Vector3 actual, Vector3 expected)
        { return actual.x == expected.x && actual.y == expected.y && actual.z == expected.z; }

        private static void ImpactProjection(Vector3 at)
        {
            AkSoundEngine.Reset();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            bool played = plugin.PlayerImpactPlayEvent(new PlayerImpactPlayback {
                x = at.x, y = at.y, z = at.z, token = "ak47" });
            string label = "impact (" + at.x + "," + at.y + "," + at.z + ") ";
            Check(played && AkSoundEngine.Posts == 1 && AkSoundEngine.Positions == 1,
                label + "posts exactly once after positioning");
            Check(Same(AkSoundEngine.Position, new Vector3(at.x, at.y, at.y)),
                label + "uses native x/y/y audio projection");
            Check(Same(plugin.emitter.transform.position, at), label + "preserves world transform depth");
            Check(AkSoundEngine.EventName == "Play_WPN_ak47_impact_01"
                && ReferenceEquals(AkSoundEngine.Emitter, plugin.emitter), label + "keeps event and emitter");
            Check(Same(AkSoundEngine.Forward, new Vector3(0, 0, 1))
                && Same(AkSoundEngine.Up, new Vector3(0, 1, 0)), label + "keeps orientation");
            Check(plugin.playerImpactNativePlaybackDepth == 0, label + "balances playback capture scope");
        }

        private static void KickProjection(Vector3 at)
        {
            AkSoundEngine.Reset();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.remotePlayers[0] = new Peer { hasPos = true, netPos = at };
            plugin.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(-90, -80, -70) };
            KickableKickAudioWire.Record[] records = { new KickableKickAudioWire.Record {
                kickId = 41, eventSeq = 1, requesterSlot = 2 } };
            plugin.PlayKickableKickAudio(records, 0);
            string label = "kick (" + at.x + "," + at.y + "," + at.z + ") ";
            Check(AkSoundEngine.Posts == 1 && AkSoundEngine.Positions == 1
                && plugin.kickableKickAudioReplayed == 1, label + "posts exactly once after positioning");
            Check(Same(AkSoundEngine.Position, new Vector3(at.x, at.y, at.y)),
                label + "projects host primary to native x/y/y");
            Check(Same(plugin.emitter.transform.position, at) && Same(plugin.remotePlayers[0].netPos, at),
                label + "preserves world transform and received pose");
            Check(AkSoundEngine.EventName == KickableKickAudioWire.EventName
                && ReferenceEquals(AkSoundEngine.Emitter, plugin.emitter), label + "keeps native event and emitter");
            Check(Same(AkSoundEngine.Forward, new Vector3(0, 0, 1))
                && Same(AkSoundEngine.Up, new Vector3(0, 1, 0)), label + "keeps orientation");
            plugin.PlayKickableKickAudio(records, 0);
            Check(AkSoundEngine.Posts == 1 && AkSoundEngine.Positions == 1
                && plugin.kickableKickAudioDuplicate == 1, label + "does not replay duplicate events");
        }

        private static void PositionRefusal()
        {
            AkSoundEngine.Reset();
            AkSoundEngine.RefusePosition = true;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Check(!plugin.PlayerImpactPlayEvent(new PlayerImpactPlayback { x = 3, y = 4, z = 9, token = "ak47" })
                && AkSoundEngine.Posts == 0 && plugin.playerImpactNativePlaybackDepth == 0,
                "impact native position refusal never posts or enters capture scope");
            plugin.remotePlayers[0] = new Peer { hasPos = true, netPos = new Vector3(3, 4, 9) };
            plugin.PlayKickableKickAudio(new[] { new KickableKickAudioWire.Record {
                kickId = 41, eventSeq = 1, requesterSlot = 0 } }, 0);
            Check(AkSoundEngine.Posts == 0 && plugin.kickableKickAudioReplayFailed == 1
                && plugin.kickableKickAudioReplayed == 0, "kick native position refusal never posts");
        }

        private static void MissingHost()
        {
            AkSoundEngine.Reset();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(3, 4, 9) };
            plugin.PlayKickableKickAudio(new[] { new KickableKickAudioWire.Record {
                kickId = 41, eventSeq = 1, requesterSlot = 2 } }, 0);
            Check(AkSoundEngine.Posts == 0 && AkSoundEngine.Positions == 0
                && plugin.kickableKickAudioMissingEmitter == 1, "missing host never borrows requester position");
        }

        public static int Main()
        {
            foreach (Vector3 at in new[] { new Vector3(3.5f, -2.25f, 10), new Vector3(10, 20, -1),
                new Vector3(-5, 0, 8), new Vector3(0, -12, -12) })
            {
                ImpactProjection(at);
                KickProjection(at);
            }
            PositionRefusal();
            MissingHost();
            Console.WriteLine("AUDIO_POSITION_PROJECTION checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
