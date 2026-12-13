using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object { }
    public struct Vector2 { public float x, y; }
    public static class Time { public static float unscaledTime; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = 255;
        static int checks, failures;
        bool IsClient, sessionStarted = true;
        byte mySlot;
        int myFloor = 1, hostFloorCounter = 1;
        uint binding = 77, sessionEpoch = 1;
        Guid wireSessionId = Guid.NewGuid();
        object manualPeer = new object();
        class Peer { public uint originBinding = 77; }
        readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer> { { 0, new Peer() } };
        readonly List<byte[]> sent = new List<byte[]>();
        uint LocalOriginBinding() { return binding; }
        void SendWorldPacket(byte[] packet, object peer) { sent.Add(packet); }
        void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }

        class CompanionProxy
        {
            public object babyAnimations, go = new object();
            public byte kind;
            public float lastStateAt;
        }
        void ApplyCompanionRecord(int slot, uint key, byte flags, byte kind, int clip, int frame, int angle,
            byte[] data, int offset, int length)
        {
            if (!companionProxies.ContainsKey(slot)) companionProxies[slot] = new Dictionary<uint, CompanionProxy>();
            companionProxies[slot][key] = new CompanionProxy { kind = kind, lastStateAt = Time.unscaledTime };
        }
        void DestroyCompanionProxy(Dictionary<uint, CompanionProxy> map, uint key, CompanionProxy proxy, string reason)
        {
            proxy.go = null;
            if (map != null) map.Remove(key);
        }
        bool TryCompanionAnchor(int slot, out Vector2 anchor) { anchor = new Vector2(); return true; }
        bool TryCompanionHoverAnchor(int slot, out Vector2 anchor) { anchor = new Vector2(); return true; }
        void DriveCompanionProxy(CompanionProxy proxy, Vector2 center, float dt) { }
        void DriveCompanionHoverProxy(CompanionProxy proxy, Vector2 center, float dt) { }

        static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }

        static LocalCompanion Actor(uint key)
        {
            return new LocalCompanion { key = key, kind = CompanionsWire.KindActor, spawnedAt = Time.unscaledTime,
                definition = new byte[] { 65 }, definitionLength = 1 };
        }

        static EtgMultiplayerPlugin Client()
        {
            return new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
        }

        void Sample()
        {
            Time.unscaledTime += CompanionStateInterval;
            SendCompanionChannel(CompanionStateInterval, true);
        }

        static void Idle(EtgMultiplayerPlugin sender)
        {
            int before = sender.sent.Count;
            uint sequence = sender.companionSequence;
            for (int tick = 0; tick < 500; tick++) sender.Sample();
            Console.WriteLine("idle slot={0} samples=500 packets={1}", sender.mySlot, sender.sent.Count - before);
            Check(sender.sent.Count == before && sender.companionSequence == sequence, "idle packets and sequence");
        }

        static void Ordering()
        {
            Time.unscaledTime = 0;
            var sender = new EtgMultiplayerPlugin { companionSequence = 8 };
            sender.companionLocalLive.Add(Actor(7));
            sender.Sample();
            sender.Sample();
            byte[] first = sender.sent[0], late = sender.sent[1];
            sender.companionRemovedKeys.Add(7);
            sender.companionLocalLive.Clear();
            sender.Sample();
            Check(sender.sent.Count == 4, "last removal sends one empty state and one end");
            byte[] empty = sender.sent.Find(packet => packet[4] == MsgCompanionState && packet[6] == 0);
            byte[] end = sender.sent.Find(packet => packet[4] == MsgCompanionEnds);
            Console.WriteLine("transition state={0} end={1}", BitConverter.ToUInt32(empty, 8), BitConverter.ToUInt32(end, 8));
            Check(BitConverter.ToUInt32(empty, 8) == 11 && BitConverter.ToUInt32(end, 8) == 12,
                "end must outrank the transition empty");
            var receiver = Client();
            receiver.HandleCompanionState(first);
            receiver.HandleCompanionState(empty);
            receiver.HandleCompanionState(late);
            Check(receiver.companionStateRejected == 1 && receiver.companionProxies[0].ContainsKey(7),
                "empty rejects late state without deleting the identity");
            receiver.HandleCompanionEnds(end);
            Check(receiver.companionEndsReceived == 1 && receiver.companionProxies.Count == 0,
                "empty arriving first cannot cancel removal");
            receiver = Client();
            receiver.HandleCompanionState(first);
            receiver.HandleCompanionEnds(end);
            receiver.HandleCompanionState(empty);
            receiver.HandleCompanionState(late);
            Check(receiver.companionProxies.Count == 0 && receiver.companionEndsReceived == 1,
                "end first rejects older live state");
            receiver = Client();
            receiver.HandleCompanionEnds(end);
            receiver.HandleCompanionState(late);
            Check(receiver.companionProxies.Count == 0, "lost empty cannot resurrect an ended key");
            Idle(sender);
            sender.companionLocalLive.Add(Actor(8));
            sender.Sample();
            byte[] resumed = sender.sent[sender.sent.Count - 1];
            receiver.HandleCompanionState(resumed);
            receiver.HandleCompanionEnds(end);
            Check(receiver.companionProxies[0].ContainsKey(8) && (resumed[CompanionsWire.StateHeader + 4]
                & CompanionsWire.FlagDefinition) != 0, "resume with definition despite late previous end");
            receiver.remotePlayers[0] = new Peer { originBinding = 99 };
            receiver.TickCompanionProxies(0f);
            Check(receiver.companionProxies.Count == 0, "binding change retires old proxy without empty packets");
            sender.binding = 99;
            sender.companionSequence = 0;
            sender.Sample();
            receiver.HandleCompanionState(sender.sent[sender.sent.Count - 1]);
            receiver.HandleCompanionState(resumed);
            Check(receiver.companionCursors[0].sequence == 1 && receiver.companionCursors[0].binding == 99,
                "new binding restarts and rejects previous binding");
            receiver.sessionEpoch++;
            receiver.TickCompanionProxies(0f);
            Check(receiver.companionProxies.Count == 0, "session reentry retires old proxy without traffic");
        }

        static void LeasesAndDefinitions()
        {
            Time.unscaledTime = 0;
            var sender = new EtgMultiplayerPlugin();
            var receiver = Client();
            LocalCompanion actor = Actor(7);
            sender.companionLocalLive.Add(actor);
            sender.SendCompanionChannel(0f, true);
            receiver.HandleCompanionState(sender.sent[0]);
            sender.SendCompanionChannel(.04f, true);
            Check(sender.sent.Count == 1, "nonempty respects sampling timer");
            sender.Sample();
            byte[] delayed = sender.sent[1];
            actor.definitionUnresolved = true;
            sender.Sample();
            byte[] empty = sender.sent[2];
            receiver.HandleCompanionState(empty);
            Check(empty[6] == 0 && receiver.companionProxies[0][7].lastStateAt == 0f, "unresolved transition does not renew lease");
            var loss = Client();
            loss.HandleCompanionState(sender.sent[0]);
            float lastLive = Time.unscaledTime;
            sender.Sample();
            loss.HandleCompanionState(sender.sent[3]);
            loss.HandleCompanionState(delayed);
            Check(sender.sent[3][6] == 0 && loss.companionStateRejected == 1 && loss.companionProxies[0][7].lastStateAt == lastLive,
                "unpaired transition retries once and rejects delayed state after first empty is lost");
            Time.unscaledTime = 1.6f;
            receiver.TickCompanionProxies(0f);
            Check(receiver.companionProxiesLive == 1, "presentation alive at 1.6s");
            Time.unscaledTime = 1.61f;
            receiver.TickCompanionProxies(0f);
            Check(receiver.companionProxies[0][7].go == null, "presentation suspended after 1.6s");
            Time.unscaledTime = 15f;
            receiver.TickCompanionProxies(0f);
            Check(receiver.companionProxies.Count == 1, "identity retained through 15s");
            Time.unscaledTime = 15.01f;
            receiver.TickCompanionProxies(0f);
            Check(receiver.companionProxies.Count == 0, "identity expired after 15s");
            Idle(sender);
            actor.definitionUnresolved = false;
            sender.Sample();
            byte[] resumed = sender.sent[sender.sent.Count - 1];
            Check(resumed[6] == 1 && resumed.Length == CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize + 1,
                "old actor resends definition on recovery");
            Time.unscaledTime += 0.36f;
            sender.Sample();
            Check(sender.sent[sender.sent.Count - 1].Length == resumed.Length - 1, "compact after definition");
            Time.unscaledTime += 2f;
            sender.Sample();
            Check(sender.sent[sender.sent.Count - 1].Length == resumed.Length, "periodic definition refresh");
        }

        static void Main()
        {
            Idle(new EtgMultiplayerPlugin());
            var client = Client();
            Idle(client);
            client.companionStateTimer = 0;
            for (uint key = 1; key <= 20; key++)
            {
                var actor = Actor(key);
                actor.definition = new byte[CompanionsWire.ActorGuidMax];
                for (int index = 0; index < actor.definition.Length; index++) actor.definition[index] = 65;
                actor.definitionLength = actor.definition.Length;
                client.companionLocalLive.Add(actor);
            }
            client.sent.Clear();
            client.SendCompanionChannel(0f, true);
            Check(client.sent.Count == 2 && client.sent[0][6] == 19 && client.sent[1][6] == 1 && client.sent[0][5] == 1
                && CompanionsWire.IsStateShape(client.sent[0], ProtocolRevision) && CompanionsWire.IsStateShape(client.sent[1], ProtocolRevision),
                "client resumes with 19+1 valid records");
            client.companionRemovedKeys.Add(20);
            client.companionLocalLive.RemoveAt(19);
            client.Sample();
            Check(client.sent[2][4] == MsgCompanionEnds && client.sent[3][6] == 19,
                "partial removal still precedes remaining state");
            client.companionRemovedKeys.Add(19);
            client.SendCompanionChannel(0f, false);
            Check(client.sent.Count == 4 && client.companionRemovedKeys.Count == 0, "unready clears pending removal without sending");
            client.companionLocalLive.Clear();
            client.Sample();
            client.Sample();
            Check(client.sent.Count == 6 && client.sent[4][6] == 0 && client.sent[5][6] == 0,
                "empty reentry without a paired end sends transition and one follow-up");
            Idle(client);
            var recovering = Actor(21);
            recovering.spawnedAt = 0f;
            client.companionLocalLive.Add(recovering);
            client.Sample();
            recovering.definitionUnresolved = true;
            client.Sample();
            recovering.definitionUnresolved = false;
            client.Sample();
            Check(client.sent[8][6] == 1 && (client.sent[8][CompanionsWire.StateHeader + 4] & CompanionsWire.FlagDefinition) != 0,
                "recovery replaces pending empty with a definition before periodic refresh");
            Ordering();
            LeasesAndDefinitions();
            Console.WriteLine("COMPANION_IDLE checks={0} failures={1}", checks, failures);
            Environment.ExitCode = failures == 0 ? 0 : 1;
        }
    }
}
