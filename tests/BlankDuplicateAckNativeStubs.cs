using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int Min(int left, int right) { return Math.Min(left, right); } }
}

public sealed class PlayerController { }
public sealed class GameManager
{
    public static bool HasInstance { get { return false; } }
    public static GameManager Instance { get { return null; } }
    public PlayerController PrimaryPlayer;
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int value;
        public PeerHandle(int number) { value = number; }
        public bool IsValid { get { return value != 0; } }
        public bool Equals(PeerHandle other) { return value == other.value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return value; }
    }
    public sealed class FrameWorkGovernor
    {
        public const int WorkClassControl = 2;
        public double WorkEstimateMs(int category) { return 0; }
        public bool TryReserveWork(int category, double estimate, double clock) { return true; }
        public void NoteWorkDeferred(int category) { }
        public void SettleWork(int category, double estimate, double duration) { }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot = 1;
            public uint originBinding = 47, connectionGeneration = 3;
            public PeerHandle handle = new PeerHandle(1);
            public float lastRx;
        }
        private sealed class BlankEffectSpec { public string Describe() { return "no-capabilities"; } }
        private sealed class SentPacket { public byte[] bytes; public PeerHandle target; }
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 8f;
        private bool HasManualPeer, hosting, sessionStarted = true;
        private byte mySlot;
        private int myFloor = 2, hostFloorCounter = 2;
        private uint sessionEpoch = 7;
        private PeerHandle manualPeer;
        private Guid admissionAttemptId;
        private readonly Guid wireSessionId = new Guid("11111111-2222-3333-4444-555555555555");
        private readonly Guid branch = new Guid("66666666-7777-8888-9999-aaaaaaaaaaaa");
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<SentPacket> sent = new List<SentPacket>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly Stopwatch profileClock = new Stopwatch();
        private static EtgMultiplayerPlugin effectOwner;
        private int effectCalls;
        private Guid CurrentBranchId() { return branch; }
        private uint BindPeerOrigin(Peer peer) { return peer.originBinding = 47; }
        private static bool IsFinite(float number) { return !float.IsNaN(number) && !float.IsInfinity(number); }
        private static double ProfileSeconds(long ticks) { return (double)ticks / Stopwatch.Frequency; }
        private void LogBoth(string text) { }
        private void PerfDeferredWork(double duration, string source) { }
        private void PerfBusinessApplied(float time, string source) { }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        { sent.Add(new SentPacket { bytes = (byte[])packet.Clone(), target = target }); }
        private static int[] CollectBlankCapabilityIds(PlayerController player, out uint revision)
        { revision = 0; return new int[0]; }
        private BlankEffectSpec ReadBlankCapability(byte[] packet, int slot) { return null; }
        private int ApplyBlankCapabilityGameplay(BlankEffectSpec spec, Vector2 center, out string detail)
        { throw new InvalidOperationException("Capability gameplay is outside this fixture."); }
        private static void ExecuteBlankEffect(Vector2 center, float radius, float duration,
            bool silent, bool walls, bool objects, bool authoritative, BlankEffectSpec capability = null)
        {
            if (capability != null)
                throw new InvalidOperationException("Native blank capabilities are outside this fixture.");
            if (effectOwner == null || !authoritative || !effectOwner.replayingBlank)
                throw new InvalidOperationException("Unexpected native effect endpoint mode.");
            effectOwner.effectCalls++;
        }
    }
}
