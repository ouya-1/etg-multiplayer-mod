using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public sealed class Transform { public Vector2 position; }
    public sealed class Renderer { public bool enabled = true; }
    public sealed class LockAnimator { public Renderer renderer = new Renderer(); }
    public sealed class Chest
    {
        public enum SpecialChestIdentifier { NORMAL, RAT }
        public readonly Transform transform = new Transform();
        public readonly LockAnimator LockAnimator = new LockAnimator();
        public int id;
        public bool IsLocked = true, IsSealed, IsLockBroken, IsOpen, IsBroken, pickedUp;
        public SpecialChestIdentifier ChestIdentifier;
        public void Unlock() { IsLocked = false; }
    }
    public sealed class PlayerConsumables { public bool InfiniteKeys; public int KeyBullets, ResourcefulRatKeys; }
    public sealed class PlayerController { public PlayerConsumables carriedConsumables = new PlayerConsumables(); }
    public enum TrackedStats { CHESTS_UNLOCKED_WITH_KEY_BULLETS }
    public sealed class GameStatsManager
    {
        public static GameStatsManager Instance = new GameStatsManager();
        public float keyOpens;
        public void RegisterStatChange(TrackedStats stat, float amount) { keyOpens += amount; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Pow(float value, float exponent) { return (float)Math.Pow(value, exponent); }
    }
    public sealed class EtgMultiplayerPlugin
    {
        /*PRODUCT_MEMBERS*/
        private sealed class EnvironmentState { public byte kind; public bool destroyed; public uint revision; }
        private enum LinkState { Connected, Connecting }
        private enum SendResult { Sent, BufferConsumed, WouldBlock, NotConnected }
        private struct PeerHandle { }
        private static class EnvelopeCodec { public static void ReturnAfterSend(byte[] packet) { } }
        private readonly List<byte[]> sends = new List<byte[]>();
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = 255;
        private const uint Magic = 0x4D475445;
        private const byte BigShotgunEnvironmentKind = 19;
        private bool IsClient, sessionStarted = true, replayingEnvironment, TransportReady = true, HasManualPeer = true;
        private bool hosting = true;
        private LinkState link = LinkState.Connected;
        private bool chestSendBlocked;
        private static bool drillOwnsChest;
        private byte mySlot = 1;
        private PeerHandle manualPeer;
        private int worldPacketsDroppedNoSession;
        private Chest currentChest;
        private static int checks, failures;
        private static class MasteryHiddenFloorRules
        {
            public static bool ShouldRejectRemoteLockBrokenChestOpen(bool isHost, bool sessionActive, bool chestLockBroken)
            {
                return isHost && sessionActive && chestLockBroken;
            }
        }
        private static Chest FindTruthChest(int id) { return Instance != null && Instance.currentChest != null && Instance.currentChest.id == id ? Instance.currentChest : null; }
        private Chest FindChestCarrySource(int id, Vector2 position) { return FindTruthChest(id); }

        private Chest AddChest(string name, int horizontal = 6)
        {
            Instance = this;
            currentChest = new Chest { id = horizontal };
            currentChest.transform.position.x = horizontal;
            return currentChest;
        }
        private byte[] State(int id, byte status, uint revision, byte kind, bool truth)
        {
            byte[] packet = BuildEnvironmentRequestPacket(id, kind, 0, Vector2.zero, revision);
            packet[24] = status;
            return packet;
        }
        private void Receive(byte[] packet)
        {
            ClearPendingEnvironmentRequestsForObject(BitConverter.ToInt32(packet, 8));
            currentChest.Unlock();
            currentChest.IsOpen = currentChest.pickedUp = true;
        }
        private static byte[] Last(List<byte[]> packets) { return packets[packets.Count - 1]; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static int EnvironmentId(byte kind, Chest chest) { return chest.id; }
        private static object NpcPersonalSource(Chest chest) { return null; }
        private bool IsChestCarrySourceTerminal(int id) { return false; }
        private static bool DrillChestInteractPrefix(Chest chest) { return !drillOwnsChest; }
        private byte[] WrapWorldPacket(byte[] inner, bool pooled) { return inner; }
        private SendResult TrySendTo(byte[] packet, PeerHandle peer)
        {
            if (chestSendBlocked) return SendResult.WouldBlock;
            SendWorldPacket(packet, peer);
            return SendResult.Sent;
        }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sends.Add(packet); }
        private void EnvironmentLogThrottled(string category, string message) { }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void CompleteBigShotgun(uint txn, byte status) { throw new NotSupportedException(); }
        private void CompleteNpcPersonalVariant(uint txn, byte status) { throw new NotSupportedException(); }
        private void ProfileRetry() { }
        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL: " + name);
        }
        /*CASE_METHODS*/
        private static void CheckLockBrokenPrefixReturnsTerminal()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.IsClient = false;
            host.hosting = true;
            host.sessionStarted = true;
            Chest broken = host.AddChest("broken", 99);
            broken.IsLockBroken = true;
            byte result = 0;
            bool cont = RejectLockBrokenChestOpenPrefix(host, 99, Vector2.zero, ref result);
            Check(!cont && result == EnvironmentAckTerminal, "lock-broken chest open prefix returns EnvironmentAckTerminal");
        }
        public static int Main()
        {
            TestChestKeyEscrow();
            CheckLockBrokenPrefixReturnsTerminal();
            Console.WriteLine("Chest key escrow checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
