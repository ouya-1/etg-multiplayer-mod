using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace UnityEngine
{
    public class GameObject
    {
        public PickupObject pickup;
        public T GetComponent<T>() where T : class { return pickup as T; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
    }
}
public class PlayerController { public int spiceCount; public bool IsGhost; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public PlayerController PrimaryPlayer = new PlayerController(), SecondaryPlayer;
    public Dungeon Dungeon = new Dungeon();
    public readonly RewardManager RewardManager = new RewardManager();
    public bool coop;
}
public class Dungeon { public int BossMasteryTokenItemId = 900; }
public static class GlobalItemIds { public static int Spice = 276; }
public class EncounterTrackable
{
    public bool unlocked = true;
    public bool PrerequisitesMet() { return unlocked; }
}
public class PickupObject
{
    public enum ItemQuality { EXCLUDED = -2, SPECIAL = -1, COMMON, D, C, B, A, S }
    public int PickupObjectId;
    public byte kind;
    public ItemQuality quality = ItemQuality.A;
    public EncounterTrackable trackable = new EncounterTrackable();
    public T GetComponent<T>() where T : class { return trackable as T; }
}
public class SevenLeafCloverItem : PickupObject { }
public class SpiceItem : PickupObject
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DoEffect(PlayerController user) { user.spiceCount++; }
}
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly List<PickupObject> Objects = new List<PickupObject>();
    public static PickupObject GetById(int id) { return Instance.Objects.Find(item => item.PickupObjectId == id); }
}
public class GenericLootTable
{
    public readonly List<WeightedGameObject> items = new List<WeightedGameObject>();
    public List<WeightedGameObject> GetCompiledRawItems() { return items; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int GetCompiledCollection(bool allowSpice = true)
    {
        int count = 0;
        if (allowSpice && GameManager.Instance.PrimaryPlayer != null)
        {
            count = GameManager.Instance.PrimaryPlayer.spiceCount;
            if (GameManager.Instance.SecondaryPlayer != null) count += GameManager.Instance.SecondaryPlayer.spiceCount;
        }
        return count;
    }
}
public class DungeonPrerequisite { public bool CheckConditionsFulfilled() { return true; } }
public class WeightedGameObject
{
    public UnityEngine.GameObject gameObject;
    public float weight = 1f;
    public DungeonPrerequisite[] additionalPrerequisites;
}
public class LootData
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool GetItemForPlayer(PlayerController player) { return player != null && player.spiceCount > 0; }
}
public class RewardManager
{
    public readonly GenericLootTable GunsLootTable = new GenericLootTable(), ItemsLootTable = new GenericLootTable();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool GetItemForPlayer(PlayerController player, bool ignorePlayerTraits = false)
    { return !ignorePlayerTraits && player != null && player.spiceCount > 0; }
}
public class UINotificationController
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int SetupTexts()
    {
        int count = GameManager.Instance.PrimaryPlayer.spiceCount;
        if (GameManager.Instance.coop) count += GameManager.Instance.SecondaryPlayer.spiceCount;
        return Math.Min(count, 3);
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PickupState { public int pickupId; public byte kind; }
        private sealed class Peer
        {
            public int assignedSlot;
            public byte spiceStage;
            public uint spiceSequence, originBinding = 1;
            public bool hasClover;
            public uint cloverSequence;
            public Guid incarnationId;
            public bool recoveryRequired;
            public float lastRx;
            public SuperhotSample superhot;
            public uint superhotSequence;
            public int superhotFloor;
        }
        // ReleasePeerOrigin also clears the accepted Superhot state; this slice does not execute it.
        private sealed class SuperhotSample { }
        private sealed class AdrenalineRoomState
        {
            public readonly Dictionary<uint, uint> RemoteAttempts = new Dictionary<uint, uint>();
        }
        private readonly Dictionary<int, AdrenalineRoomState> adrenalineRooms = new Dictionary<int, AdrenalineRoomState>();
        private sealed class Bindings { public void Release(uint binding) { } }
        private readonly Bindings originBindings = new Bindings();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<string, Dictionary<int, int>> personalRewardRolls = new Dictionary<string, Dictionary<int, int>>();
        private static readonly List<byte[]> sent = new List<byte[]>();
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted, IsClient, ready = true;
        private byte mySlot = 1;
        private uint sessionEpoch = 123;
        private sealed class FloorDescriptor
        { public uint epoch = 123; public int generation = 2, seed = 40; public string scene = "tt_castle"; }
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
        private bool generationAssemblyOpen, clientGenAuthComplete = true, pendingFoyerRestart;
        private bool generationRemoteClover, hostContinuationPending;
        private HostCheckpoint continuingHostCheckpoint;
        private sealed class HostCheckpoint
        {
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }
        private sealed class CheckpointPlayer { public RecoveryInventory inventory; }
        private sealed class RecoveryInventory
        {
            public readonly List<RecoveryEquipment> passives = new List<RecoveryEquipment>();
        }
        private sealed class RecoveryEquipment { public PickupState state; }
        private bool RemoteTeamHasClover() { return false; }
        private object generationAssemblyDungeon;
        private Dictionary<string, string> hostAssemblyReads;
        private int hostAssemblyReadsFloor = -1, hostDungeonLayoutFloor = 2, hostDungeonLayoutSeed = 40;
        private uint hostDungeonLayoutEpoch = 123;
        private byte[] hostDungeonLayout = new byte[] { 1 }, hostGenAuthorityBytes, hostGenAuthorityDigest;
        private string hostGenAuthorityEncoded;
        private uint hostGenAuthorityEpoch;
        private int hostGenAuthorityFloor, hostGenAuthorityKeys, hostGenAuthorityCursor;
        private float hostGenAuthorityNextSend;
        private const string DungeonLayoutKey = "DL:1";
        private readonly Dictionary<string, string> clientGenAuthority = new Dictionary<string, string>();
        private int clientGenAuthorityFloor, genAuthorityMissLogged;
        private uint clientGenAuthorityEpoch;
        private static bool genDiagOpen;
        private static readonly Dictionary<string, string> genDiagSeen = new Dictionary<string, string>();
        private static readonly List<string> genDiagOrder = new List<string>();
        private static uint genDiagSeqHash;
        private static int genDiagCalls, genDiagFloor;
        private static string genDiagFlow, genDiagInputs;
        private static float genDiagOpenedAt;
        private int localLayoutFloor = -1;
        private uint localLayoutHash;
        private void FreezeGeneratedEnvironmentIdentities() { }
        private static string DescribeGenerationInputs() { return "fake_engine"; }
        private static byte[] ComputeGenAuthSha256(byte[] bytes) { return new byte[32]; }
        private const uint Magic = 0x4D475445;
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f;
        private bool LocalVitalsReady() { return sessionStarted && ready; }
        private void SendWorldPacket(byte[] packet, int destination) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private int manualPeer;
        private static void RetirePlayerShotPeer(Peer peer) { }
        private void LogBoth(string message) { }
        private static byte EquipmentKind(PickupObject item) { return item.kind; }
        private static PickupState CapturePickupState(PickupObject item)
        { return new PickupState { pickupId = item.PickupObjectId, kind = item.kind }; }
        private static int checkedCount;
        private static void Check(bool valid, string label)
        {
            checkedCount++;
            if (!valid) throw new Exception("FAIL " + label);
        }
        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.spice.clr.fake");
            int failed = 0;
            try
            {
                Run(harmony);
                return 0;
            }
            catch (Exception error) { failed = 1; Console.Error.WriteLine(error); return 1; }
            finally
            {
                harmony.UnpatchSelf();
                Console.WriteLine("SUMMARY checks=" + checkedCount + " failed=" + failed
                    + " Harmony=fake_engine native_game=false");
            }
        }
        private static void Run(Harmony harmony)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { sessionStarted = true };
            Instance = host;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GameManager.Instance.SecondaryPlayer = new PlayerController { spiceCount = 9 };
            Peer first = new Peer { assignedSlot = 1, spiceStage = 1 };
            host.peers[1] = first;
            host.peers[2] = new Peer { assignedSlot = 2, spiceStage = 1 };
            host.peers[3] = new Peer { assignedSlot = 3, spiceStage = 1 };
            GenericLootTable table = new GenericLootTable();
            Check(table.GetCompiledCollection() == 9, "native fake baseline only local primary/secondary");
            Check(!new LootData().GetItemForPlayer(player), "native fake baseline host personal cross-quality false");
            host.InstallSpiceHooks(harmony);
            Check(table.GetCompiledCollection() == 3, "four-slot shared collection and no secondary double count");
            Check(table.GetCompiledCollection(false) == 0, "allowSpice false retained");
            Check(new LootData().GetItemForPlayer(player), "team Spice cross-quality without host addiction");
            Check(new RewardManager().GetItemForPlayer(player), "RewardManager team qualification");
            Check(!new RewardManager().GetItemForPlayer(player, true), "ignorePlayerTraits retained");
            Check(!new LootData().GetItemForPlayer(null), "original null player qualification retained");
            GameManager.Instance.coop = true;
            Check(new UINotificationController().SetupTexts() == 3, "quote shared stage not double sum");
            player.IsGhost = true;
            Check(SpiceLootCount(player, false) == 3, "ghost keeps consumed Spice contribution");
            player.spiceCount = 1;
            Check(table.GetCompiledCollection() == 4, "four-plus capped transmitted stage");
            host.peers[3].lastRx = PeerTimeout;
            Check(table.GetCompiledCollection() == 3, "expired peer excluded");
            host.peers[2].recoveryRequired = true;
            Check(table.GetCompiledCollection() == 2, "pending recovery peer excluded");
            first.assignedSlot = 0;
            Check(table.GetCompiledCollection() == 1, "unassigned peer excluded");
            first.assignedSlot = 1;
            host.sessionStarted = false;
            Check(table.GetCompiledCollection() == 10, "nonnetwork native collection preserved");
            Check(SpiceLootCount(GameManager.Instance.SecondaryPlayer, true) == 9, "nonnetwork secondary original count");
            host.sessionStarted = true;
            sent.Clear();
            SpiceItem spice = new SpiceItem { PickupObjectId = 276, kind = 3 };
            spice.DoEffect(player);
            Check(player.spiceCount == 2 && sent.Count == 1 && sent[0][6] == 3, "real postfix sees post-increment count");
            spice.DoEffect(new PlayerController());
            Check(sent.Count == 1, "other local player not network producer");

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { sessionStarted = true, IsClient = true };
            Instance = client;
            sent.Clear();
            player.spiceCount = 7;
            client.PublishSpiceState();
            byte[] report = sent[0];
            Check(report.Length == 12 && report[4] == MsgSpiceState && report[5] == 1 && report[6] == 4
                && report[7] == ProtocolRevision, "wire own count not item-stack count");
            Check(SpiceShapeForTest(report), "actual source shape accepts report");
            Check(!SpiceShapeForTest(new byte[11]), "short shape");
            foreach (int offset in new int[] { 5, 6, 7, 8 })
            {
                byte[] bad = (byte[])report.Clone();
                bad[offset] = offset == 5 || offset == 6 ? (byte)5 : (byte)0;
                Check(!SpiceShapeForTest(bad), "shape rejects invalid offset " + offset);
            }
            first.spiceSequence = 0;
            report[5] = 3;
            Instance = host;
            sent.Clear();
            host.HandleSpiceState(report, first);
            Check(first.spiceStage == 4 && host.peers[3].spiceStage == 1, "admitted connection not packet claimed slot");
            Check(sent.Count == 1 && sent[0][5] == 0 && sent[0][6] == 4, "host publishes shared result");
            byte[] state = sent[0];
            host.HandleSpiceState(report, first);
            Check(sent.Count == 1, "duplicate report no extra apply");
            first.spiceSequence = 2;
            host.HandleSpiceState(report, first);
            Check(first.spiceSequence == 2, "old report cannot overwrite new peer state");
            host.ReleasePeerOrigin(first);
            Check(first.spiceSequence == 0 && first.spiceStage == 0, "released connection clears contribution and watermark");
            host.HandleSpiceState(report, first);
            Check(first.spiceSequence == 1 && first.spiceStage == 4, "rebound peer accepts fresh report sequence");
            Instance = client;
            client.HandleSpiceState(state);
            Check(SpiceLootCount(player, false) == 4 && player.spiceCount == 7, "client mirror never writes team count to owner");
            byte[] wrongOrigin = (byte[])state.Clone();
            wrongOrigin[5] = 1;
            wrongOrigin[6] = 0;
            Array.Copy(BitConverter.GetBytes(99u), 0, wrongOrigin, 8, 4);
            client.HandleSpiceState(wrongOrigin);
            Check(client.spiceStage == 4, "uplink is not host state");
            byte[] stale = (byte[])state.Clone(); stale[6] = 0;
            client.HandleSpiceState(stale);
            Check(client.spiceStage == 4, "same sequence cannot erase adopted state");
            sent.Clear();
            client.TickSpice(0f); client.TickSpice(0.25f);
            Check(sent.Count == 1, "periodic heartbeat bounded half-second");
            client.TickSpice(0.25f);
            Check(sent.Count == 2, "heartbeat re-publishes after loss");
            client.ready = false; client.PublishSpiceState();
            Check(sent.Count == 2, "native readiness fake still gates producer");
            client.ResetSpiceForTest();
            Check(client.spiceStage == 0 && client.spiceStateSequence == 0 && client.spiceReportSequence == 0
                && client.spiceSendTimer == 0f, "actual reset statements clear new session state");

            PickupObjectDatabase.Instance.Objects.Add(spice);
            foreach (PickupObject.ItemQuality quality in new PickupObject.ItemQuality[] {
                PickupObject.ItemQuality.B, PickupObject.ItemQuality.A, PickupObject.ItemQuality.S })
                PickupObjectDatabase.Instance.Objects.Add(new PickupObject { PickupObjectId = 100 + (int)quality, kind = 3, quality = quality });
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
                GameManager.Instance.RewardManager.ItemsLootTable.items.Add(new WeightedGameObject {
                    gameObject = new UnityEngine.GameObject { pickup = pickup } });
            PickupState original = new PickupState { pickupId = 276, kind = 3 };
            Instance = host;
            for (int slot = 0; slot <= 3; slot++)
                Check(ReferenceEquals(original, host.RollPersonalRewardState(original, slot, "spice")), "Spice copy exact slot " + slot);
            Check(!host.personalRewardRolls.ContainsKey("spice"), "Spice copy does not consume reroll RNG/cache");
            for (int token = 0; token < 30; token++)
                for (int slot = 1; slot <= 3; slot++)
                {
                    string key = "active:" + token;
                    int result = host.RollPersonalRewardIdForTest(104, 3, slot, key);
                    Check(result != 276 && PickupObjectDatabase.GetById(result).kind == 3, "ordinary reroll no second Spice draw");
                    Check(host.RollPersonalRewardIdForTest(104, 3, slot, key) == result, "token slot replay cached");
                }
            PickupObjectDatabase.Instance.Objects.Add(new PickupObject { PickupObjectId = 900, kind = 2 });
            Check(host.RollPersonalRewardIdForTest(900, 2, 2, "master") == 900, "Master Round unchanged");
            Check(host.RollPersonalRewardIdForTest(85, 4, 2, "heart") == 85, "ordinary consumables unchanged");
            foreach (int reads in new int[] { 1, 2 })
            {
                FieldInfo field = typeof(PlayerController).GetField("spiceCount");
                List<CodeInstruction> input = new List<CodeInstruction>();
                for (int index = 0; index < reads; index++) input.Add(new CodeInstruction(OpCodes.Ldfld, field));
                CodeInstruction[] output = SpiceCountTranspiler(input).ToArray();
                Check(output.Length == reads * 2 && output[0].opcode == OpCodes.Ldc_I4_0
                    && output[1].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SpiceLootCount")), "count site transformed " + reads);
                if (reads == 2) Check(output[2].opcode == OpCodes.Ldc_I4_1, "second native count site skipped once");
            }

            Instance = host;
            player.spiceCount = 1;
            first.spiceStage = 2;
            host.OpenGenerationDiag();
            Check(host.generationSpiceStage == 3 && table.GetCompiledCollection() == 3, "generation freezes host team stage");
            first.spiceStage = 4;
            Check(table.GetCompiledCollection() == 3, "host assembly does not switch to later live state");
            FreezeGenerationAssemblyReads();
            Check(!host.generationAssemblyOpen && table.GetCompiledCollection() == 4, "finished host assembly resumes live state");
            host.CaptureHostGenAuthoritySnapshot(2, genDiagSeen, "fake");
            Check(host.hostGenAuthorityEncoded.Contains("P:Spice\t3\n"), "actual generation snapshot carries frozen count");
            Instance = client;
            client.ready = true;
            client.spiceStage = 4;
            client.ApplyHostGenAuthoritySnapshot(2, 123, host.hostGenAuthorityEncoded);
            client.OpenGenerationDiag();
            Check(client.generationSpiceStage == 3 && table.GetCompiledCollection() == 3, "client assembly uses snapshot not live heartbeat");
            client.spiceStage = 1;
            Check(table.GetCompiledCollection() == 3, "later live mirror cannot alter assembling floor");
            FreezeGenerationAssemblyReads();
            Check(table.GetCompiledCollection() == 1, "client assembly exit resumes live mirror");
            foreach (string invalid in new string[] { "", "5", "-1", "not-a-count" })
            {
                client.clientGenAuthComplete = true;
                client.pendingFoyerRestart = false;
                string encoded = "DL:1\tAQ==\n" + (invalid == "" ? "" : "P:Spice\t" + invalid + "\n");
                client.ApplyHostGenAuthoritySnapshot(2, 123, encoded);
                Check(client.pendingFoyerRestart && !client.clientGenAuthComplete && client.clientGenAuthority.Count == 0,
                    "generation boundary rejects missing or invalid count " + invalid);
            }
        }
    }
    public static class DungeonLayoutCodec
    {
        public static bool ValidatePayload(byte[] bytes, uint epoch, int floor, int seed, string scene, out string failure)
        { failure = "fake_layout"; return bytes != null && bytes.Length == 1; }
    }
}
