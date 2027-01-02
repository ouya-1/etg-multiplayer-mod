using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestHostCheckpointState()
    {
        GameStatsManager native = GameStatsManager.Instance;
        FieldInfo session = typeof(GameStatsManager).GetField("m_sessionStats", Hidden);
        FieldInfo saved = typeof(GameStatsManager).GetField("m_savedSessionStats", Hidden);
        FieldInfo synergies = typeof(GameStatsManager).GetField("m_sessionSynergies", Hidden);
        object oldSession = session.GetValue(native), oldSaved = saved.GetValue(native), oldSynergies = synergies.GetValue(native);
        object oldGeneration = GetModField("checkpointGenerationContext");
        uint oldSequence = GateValue<uint>(GetModField("localVitals"), "sequence");
        try
        {
            object owner = InvokeEquipmentResult("CaptureCheckpointPlayer", false);
            byte[] playerBytes = (byte[])PickupStaticCall("EncodeCheckpointPlayer", owner);
            Check(ReferenceEquals(oldSession, session.GetValue(native)) && ReferenceEquals(oldSaved, saved.GetValue(native)),
                "taking a host checkpoint does not commit or clear native session statistics");
            Check(PickupStaticCall("DecodeCheckpointPlayer", playerBytes) != null,
                "host checkpoint player includes bounded native inventory, vitals, statistics and synergies");
            byte[] damaged = new byte[playerBytes.Length - 1];
            Array.Copy(playerBytes, damaged, damaged.Length);
            Check(PickupStaticCall("DecodeCheckpointPlayer", damaged) == null,
                "a truncated checkpoint participant cannot be restored");

            GameStats current = new GameStats(), previous = new GameStats();
            current.SetStat(TrackedStats.ENEMIES_KILLED, 11f);
            previous.SetStat(TrackedStats.ENEMIES_KILLED, 19f);
            SetField(owner, "sessionStats", current); SetField(owner, "savedStats", previous);
            PickupStaticCall("RestoreCheckpointNativeStats", owner);
            PickupStaticCall("RestoreCheckpointNativeStats", owner);
            Check(((GameStats)session.GetValue(native)).GetStatValue(TrackedStats.ENEMIES_KILLED) == 11f
                && ((GameStats)saved.GetValue(native)).GetStatValue(TrackedStats.ENEMIES_KILLED) == 19f,
                "replaying native statistics replacement does not double cumulative kills");
            current.SetStat(TrackedStats.ENEMIES_KILLED, 999f);
            Check(((GameStats)session.GetValue(native)).GetStatValue(TrackedStats.ENEMIES_KILLED) == 11f,
                "restored native statistics are independent copies of the checkpoint");
            session.SetValue(native, oldSession); saved.SetValue(native, oldSaved); synergies.SetValue(native, oldSynergies);

            object checkpoint = NewRecoveryObject("HostCheckpoint");
            Guid host = (Guid)GetModField("participantId");
            SetField(checkpoint, "id", Guid.NewGuid()); SetField(checkpoint, "host", host);
            SetField(checkpoint, "created", DateTime.UtcNow.Ticks); SetField(checkpoint, "epoch", 1234u);
            SetField(checkpoint, "hostSeed", 438270);
            SetField(checkpoint, "incomeBranch", Guid.NewGuid());
            SetField(checkpoint, "layout", PickupStaticCall("CheckpointLayoutHash"));
            object floor = NewRecoveryObject("FloorDescriptor");
            SetField(floor, "epoch", 1234u); SetField(floor, "generation", 1); SetField(floor, "seed", 446189);
            SetField(floor, "nextIndex", 2); SetField(floor, "scene", "tt_castle");
            RunDifficultyRules difficulty = RunDifficultyRules.CreateHard();
            difficulty.ActiveFloorPlayerCount = 4;
            SetField(floor, "difficultyRules", difficulty);
            SetField(checkpoint, "DifficultyRules", difficulty);
            SetField(checkpoint, "floor", floor);
            object context = PickupStaticCall("CaptureCheckpointNativeContext");
            SetField(checkpoint, "native", context);
            IDictionary players = GateValue<IDictionary>(checkpoint, "players");
            IDictionary stats = GateValue<IDictionary>(checkpoint, "stats");
            IDictionary lives = GateValue<IDictionary>(checkpoint, "lives");
            for (int slot = 0; slot < 4; slot++)
            {
                object player = PickupStaticCall("DecodeCheckpointPlayer", playerBytes);
                Guid identity = slot == 0 ? host : Guid.NewGuid();
                SetField(player, "slot", (byte)slot); SetField(player, "identity", identity);
                players[slot] = player;
                object row = NewRecoveryObject("PlayerRunStats");
                SetField(row, "character", GateValue<byte>(GateValue<object>(player, "inventory"), "character"));
                SetField(row, "damageDealt", 12.5d + slot); SetField(row, "kills", 3);
                stats[slot] = row;
                object life = NewRecoveryObject("CoopLife");
                SetField(life, "identity", identity);
                lives[slot] = life;
            }
            byte[] encoded = (byte[])PickupStaticCall("EncodeHostCheckpoint", checkpoint);
            int dif1Offset = encoded.Length - 36;
            Check(BitConverter.ToUInt32(encoded, dif1Offset) == DifficultyContinuationWire.Dif1Magic,
                "current host checkpoints end in a 36-byte DIF1 block");
            damaged = new byte[dif1Offset];
            Array.Copy(encoded, damaged, damaged.Length);
            Check(PickupStaticCall("DecodeHostCheckpoint", damaged) == null,
                "current host checkpoints require DIF1");
            object decoded = PickupStaticCall("DecodeHostCheckpoint", encoded);
            Check(decoded != null && GateValue<RunDifficultyRules>(decoded, "DifficultyRules").Equals(difficulty),
                "a host checkpoint preserves the locked floor rules");
            Check(decoded != null && Convert.ToBase64String(encoded) == Convert.ToBase64String(
                (byte[])PickupStaticCall("EncodeHostCheckpoint", decoded)),
                "a four-player host checkpoint round-trips every identity and native/cooperative counter");
            damaged = new byte[encoded.Length + 1];
            Array.Copy(encoded, damaged, encoded.Length);
            Check(PickupStaticCall("DecodeHostCheckpoint", damaged) == null,
                "unexpected trailing checkpoint data fails closed");
            SetField(players[1], "identity", host);
            Check(CheckpointEncodingRejected(checkpoint), "two participants cannot occupy one saved identity");
            players[1] = GateValue<IDictionary>(decoded, "players")[1];
            SetField(stats[2], "damageDealt", double.NaN);
            Check(CheckpointEncodingRejected(checkpoint), "non-finite cooperative statistics cannot be checkpointed");
            stats[2] = GateValue<IDictionary>(decoded, "stats")[2];
            SetField(floor, "scene", "../tt_castle");
            Check(CheckpointEncodingRejected(checkpoint), "checkpoint destinations cannot escape the native scene namespace");
            SetField(floor, "scene", "tt_castle");

            string path = Path.Combine(SaveManager.SavePath, "host-checkpoint-codec.bin");
            InvokeCheckpointFileWrite(path, encoded);
            SetField(decoded, "created", GateValue<long>(decoded, "created") + 1);
            byte[] updated = (byte[])PickupStaticCall("EncodeHostCheckpoint", decoded);
            InvokeCheckpointFileWrite(path, updated);
            Check(Convert.ToBase64String((byte[])PickupStaticCall("ReadRecoveryFile", path, (byte)1))
                == Convert.ToBase64String(updated)
                && Convert.ToBase64String((byte[])PickupStaticCall("ReadRecoveryFile", path + ".bak", (byte)1))
                    == Convert.ToBase64String(encoded),
                "atomic host checkpoint publication retains the previous complete checksummed file");
            byte[] packed = (byte[])PickupStaticCall("PackRecoveryFile", (byte)1, encoded);
            Check(BitConverter.ToUInt16(packed, 4) == (ReadTestGuid(encoded, 0) == Guid.Empty ? 22 : 21),
                "team mastery checkpoints use HCP 21 for stock or HCP 22 for the stable catalog");
            Check(PickupStaticCall("UnpackRecoveryFile", (byte)2, packed) == null,
                "host checkpoints cannot be misread as client recovery journals");
            packed[packed.Length - 1] ^= 1;
            Check(PickupStaticCall("UnpackRecoveryFile", (byte)1, packed) == null,
                "host checkpoint SHA256 rejects corrupted payloads before decoding or mutation");

            TestLegacyCheckpointTurbo(decoded);

            GameStats generationStats = GateValue<GameStats>(context, "generationStats");
            generationStats.SetStat(TrackedStats.ENEMIES_KILLED, 314f);
            HashSet<GungeonFlags> flags = GateValue<HashSet<GungeonFlags>>(context, "flags");
            flags.Add(GungeonFlags.BOSSKILLED_DRAGUN);
            bool realFlag = native.m_flags.Contains(GungeonFlags.BOSSKILLED_DRAGUN);
            SetField(mod, "checkpointGenerationContext", context);
            Check(native.GetFlag(GungeonFlags.BOSSKILLED_DRAGUN)
                && native.GetPlayerStatValue(TrackedStats.ENEMIES_KILLED) == 314f
                && native.m_flags.Contains(GungeonFlags.BOSSKILLED_DRAGUN) == realFlag,
                "restored generation queries use checkpoint prerequisites without overwriting lifetime unlocks");
            SetField(mod, "checkpointGenerationContext", oldGeneration);
            Write("HOST CHECKPOINT bytes=" + encoded.Length + " playerBytes=" + playerBytes.Length);
            TestCheckpointTransferCodec();
        }
        catch (Exception error) { Check(false, "host checkpoint fixture: " + error); }
        finally
        {
            session.SetValue(native, oldSession); saved.SetValue(native, oldSaved); synergies.SetValue(native, oldSynergies);
            SetField(mod, "checkpointGenerationContext", oldGeneration);
            SetField(GetModField("localVitals"), "sequence", oldSequence);
        }
    }

    private void TestLegacyCheckpointTurbo(object checkpoint)
    {
        object context = GateValue<object>(checkpoint, "native");
        foreach (bool turbo in new bool[] { true, false })
        foreach (bool rainbow in new bool[] { false, true })
        {
            SetField(context, "turbo", turbo);
            SetField(context, "rainbow", rainbow);
            byte[] legacy = (byte[])PickupStaticCall("EncodeHostCheckpoint", checkpoint);
            Array.Resize(ref legacy, legacy.Length - DifficultyContinuationWire.Dif1BlockLength - 1);
            for (ushort version = 16; version <= 18; version++)
            {
                string label = "HCP " + version + " turbo=" + turbo + " rainbow=" + rainbow;
                object migrated = PickupStaticCall("DecodeHostCheckpointBody", legacy, version);
                Check(migrated != null && GateValue<bool>(migrated, "DifficultyMigratedFromLegacy"), label + " migrates");
                if (migrated == null) continue;
                RunDifficultyRules rules = GateValue<RunDifficultyRules>(migrated, "DifficultyRules");
                Check(rules.HasFlag(RunDifficultyRules.FlagTurbo) == turbo
                    && rules.HasFlag(RunDifficultyRules.FlagRainbow) == rainbow && rules.ActiveFloorPlayerCount == 4
                    && GateValue<RunDifficultyRules>(GateValue<object>(migrated, "floor"), "difficultyRules").Equals(rules),
                    label + " preserves native modes in the checkpoint and floor rules");

                byte[] current = (byte[])PickupStaticCall("EncodeHostCheckpoint", migrated);
                object restored = PickupStaticCall("DecodeHostCheckpoint", current);
                Check(restored != null && !GateValue<bool>(restored, "DifficultyMigratedFromLegacy")
                    && GateValue<RunDifficultyRules>(restored, "DifficultyRules").Equals(rules)
                    && GateValue<RunDifficultyRules>(GateValue<object>(restored, "floor"), "difficultyRules").Equals(rules),
                    label + " preserves both rules on DIF1 reload without migrating again");
            }
        }
    }

    private object InvokeEquipmentResult(string name, params object[] arguments)
    {
        return typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden).Invoke(mod, arguments);
    }

    private bool CheckpointEncodingRejected(object checkpoint)
    {
        try { PickupStaticCall("EncodeHostCheckpoint", checkpoint); return false; }
        catch (TargetInvocationException error) { return error.InnerException is InvalidDataException; }
    }

    private static void InvokeCheckpointFileWrite(string path, byte[] bytes)
    {
        PickupStaticCall("WriteRecoveryFile", path, (byte)1, bytes);
    }

    private static bool ReceiveCheckpointTest(ref object receiver, byte[] packet)
    {
        object[] arguments = new object[] { receiver, packet };
        bool complete = (bool)PickupStaticCall("ReceiveCheckpointChunk", arguments);
        receiver = arguments[0];
        return complete;
    }

    private void TestCheckpointTransferCodec()
    {
        byte[] payload = new byte[2600];
        for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i * 17 + 3);
        Type type = typeof(EtgMultiplayerPlugin).GetNestedType("CheckpointSender", BindingFlags.NonPublic);
        object sender = Activator.CreateInstance(type, new object[] { payload });
        Guid id = Guid.NewGuid(), host = Guid.NewGuid(), process = Guid.NewGuid();
        byte[][] packets = new byte[3][];
        for (int i = 0; i < 3; i++)
            packets[i] = (byte[])PickupStaticCall("BuildCheckpointPacket", (byte)4, (byte)2, 701u, 2,
                id, host, process, sender, i * 896);
        Check(IsComplete(packets[0]) && packets[0].Length == 1000 && IsComplete(packets[2]),
            "checkpoint chunks stay below UDP fragmentation size and validate a partial tail");
        object receiver = null;
        Check(!ReceiveCheckpointTest(ref receiver, packets[2]) && !ReceiveCheckpointTest(ref receiver, packets[2])
            && GateValue<int>(receiver, "received") == 1,
            "duplicate out-of-order checkpoint chunks do not advance completion twice");
        Check(!ReceiveCheckpointTest(ref receiver, packets[0]) && ReceiveCheckpointTest(ref receiver, packets[1])
            && Convert.ToBase64String(payload) == Convert.ToBase64String(GateValue<byte[]>(receiver, "bytes")),
            "only the complete SHA256-matching snapshot becomes available after missing chunks arrive");
        byte[] invalid = (byte[])packets[0].Clone();
        Put(invalid, 64, BitConverter.GetBytes(256 * 1024 + 1));
        receiver = null;
        Check(!IsComplete(invalid) && !ReceiveCheckpointTest(ref receiver, invalid) && receiver == null,
            "oversized player transfer is rejected before allocating its receive buffer");
        invalid = (byte[])packets[0].Clone();
        Put(invalid, 68, BitConverter.GetBytes(1));
        Check(!IsComplete(invalid), "unaligned checkpoint chunks cannot overlap another chunk's bytes");
        invalid = (byte[])packets[0].Clone();
        invalid[7] ^= 1;
        Check(!IsComplete(invalid), "checkpoint traffic requires the exact protocol revision");
        invalid = (byte[])packets[0].Clone();
        Put(invalid, 48, Guid.Empty.ToByteArray());
        Check(!IsComplete(invalid), "checkpoint transfer requires a concrete recipient process identity");
        receiver = null;
        invalid = (byte[])packets[0].Clone();
        invalid[104] ^= 1;
        ReceiveCheckpointTest(ref receiver, invalid);
        ReceiveCheckpointTest(ref receiver, packets[1]);
        Check(!ReceiveCheckpointTest(ref receiver, packets[2]),
            "a complete but corrupted transfer is never accepted as a snapshot");
        ReceiveCheckpointTest(ref receiver, packets[0]);
        ReceiveCheckpointTest(ref receiver, packets[1]);
        Check(ReceiveCheckpointTest(ref receiver, packets[2]),
            "a corrected retransmission can replace a rejected corrupt assembly without another allocation");
    }

    private void TestHostCheckpointGuards()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        foreach (string name in new string[] { "recoveryRuntimeEnabled", "hostCheckpointBarrier", "clientCheckpointBarrier",
            "pendingHostCheckpoint", "availableHostCheckpoint", "currentFloorDescriptor", "clientLoadingFloor",
            "hostFloorLoading", "nativeFloorLoadDepth", "hasPendingRoomSeal", "floorReadySendTimer",
            "coopLifeRevision", "coopLifeSendTimer", "statsTimer", "vitalsBroadcastTimer", "settlementFinalized" })
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
            fields[field] = field.GetValue(mod);
        }
        foreach (string name in new string[] { "pendingEnemyHits", "pendingDrops", "pendingProjectileContacts",
            "pendingLocalDrops", "netPickupsById", "pickupOutcomes" })
            maps[name] = new Hashtable(PickupMap(name));
        GameManager gm = GameManager.Instance;
        PlayerController native = gm.PrimaryPlayer;
        PlayerInputState input = native.CurrentInputState;
        bool loading = gm.IsLoadingLevel;
        uint sequence = GateValue<uint>(GetModField("localVitals"), "sequence");
        using (UdpClient transport = NewTestSocket())
        using (UdpClient socket = NewTestSocket())
        using (UdpClient stranger = NewTestSocket())
        {
            try
            {
                foreach (string name in maps.Keys) PickupMap(name).Clear();
                SetField(mod, "udp", transport); SetField(mod, "manualPeer", null);
                SetField(mod, "hosting", true); SetField(mod, "sessionStarted", true);
                SetField(mod, "sessionEpoch", 700u); SetField(mod, "mySlot", (byte)0);
                SetField(mod, "hostFloorCounter", 1); SetField(mod, "settlementFinalized", false);
                SetField(mod, "recoveryRuntimeEnabled", true);
                IPEndPoint endpoint = (IPEndPoint)socket.Client.LocalEndPoint;
                Guid identity = Guid.NewGuid(), process = Guid.NewGuid(), host = (Guid)GetModField("participantId");
                object peer = MakeConnection(endpoint, 1, identity);
                SetField(peer, "processIdentity", process);
                PickupMap("peers")[endpoint] = peer; PickupMap("participants")[identity] = peer;
                object barrier = NewRecoveryObject("HostCheckpointBarrier");
                Guid id = Guid.NewGuid();
                SetField(barrier, "id", id);
                object floor = NewRecoveryObject("FloorDescriptor");
                SetField(floor, "epoch", 700u); SetField(floor, "generation", 2);
                SetField(barrier, "floor", floor);
                GateValue<IDictionary>(barrier, "roster")[identity] = peer;
                SetField(mod, "hostCheckpointBarrier", barrier);
                byte[] quiet = (byte[])PickupStaticCall("BuildCheckpointPacket", (byte)2, (byte)1, 700u, 2,
                    id, host, process, null, 0);
                Invoke("HandleCheckpointPacket", quiet, (IPEndPoint)stranger.Client.LocalEndPoint);
                Check(GateValue<HashSet<Guid>>(barrier, "quiet").Count == 0,
                    "an unassigned endpoint cannot confirm a checkpoint for another participant");
                byte[] wrong = (byte[])quiet.Clone();
                Put(wrong, 48, Guid.NewGuid().ToByteArray());
                Invoke("HandleCheckpointPacket", wrong, endpoint);
                Check(GateValue<HashSet<Guid>>(barrier, "quiet").Count == 0,
                    "a previous or different process cannot confirm this checkpoint");
                wrong = (byte[])quiet.Clone();
                Put(wrong, 8, BitConverter.GetBytes(699u));
                Invoke("HandleCheckpointPacket", wrong, endpoint);
                wrong = (byte[])quiet.Clone(); wrong[6] = 2;
                Invoke("HandleCheckpointPacket", wrong, endpoint);
                Check(GateValue<HashSet<Guid>>(barrier, "quiet").Count == 0,
                    "old-epoch and falsely claimed slot confirmations are rejected");
                Invoke("HandleCheckpointPacket", quiet, endpoint);
                Invoke("HandleCheckpointPacket", quiet, endpoint);
                Check(GateValue<HashSet<Guid>>(barrier, "quiet").Count == 1,
                    "repeated confirmations from the original endpoint/process count only once");

                object player = InvokeEquipmentResult("CaptureCheckpointPlayer", false);
                SetField(player, "identity", identity); SetField(player, "slot", (byte)1);
                byte[] bytes = (byte[])PickupStaticCall("EncodeCheckpointPlayer", player);
                object sender = Activator.CreateInstance(typeof(EtgMultiplayerPlugin).GetNestedType(
                    "CheckpointSender", BindingFlags.NonPublic), new object[] { bytes });
                SetField(barrier, "capturing", true);
                for (int offset = 0; offset < bytes.Length; offset += 896)
                    Invoke("HandleCheckpointPacket", PickupStaticCall("BuildCheckpointPacket", (byte)4, (byte)1, 700u, 2,
                        id, host, process, sender, offset), endpoint);
                Check(GateValue<IDictionary>(barrier, "players").Count == 1
                    && GateValue<Guid>(GateValue<IDictionary>(barrier, "players")[1], "identity") == identity,
                    "the host accepts one complete player snapshot only under its reserved identity and slot");
                IPEndPoint source = new IPEndPoint(IPAddress.Any, 0);
                byte[] receipt = socket.Receive(ref source);
                Check(receipt[4] == 0x0E && receipt[5] == 5
                    && ReadTestGuid(receipt, 48) == process,
                    "the completed snapshot receipt returns to the same participant process over UDP");

                SetField(gm, "m_loadingLevel", true);
                native.CurrentInputState = PlayerInputState.NoInput;
                Check((bool)InvokeEquipmentResult("LocalCheckpointQuiet"),
                    "snapshot draining remains possible after native delayed loading locks input and sets IsLoadingLevel");
                SetField(gm, "m_loadingLevel", loading);
                native.CurrentInputState = input;
                SetField(mod, "pendingHostCheckpoint", NewRecoveryObject("HostCheckpoint"));
                long loads = (long)GetModField("nativeDescriptorLoads");
                Invoke("ResetFloorDescriptors");
                Check(GetModField("hostCheckpointBarrier") == null && GetModField("pendingHostCheckpoint") == null
                    && (long)GetModField("nativeDescriptorLoads") == loads,
                    "a run reset cancels unfinished checkpoint work without dispatching its obsolete floor load");
                SetField(mod, "pendingHostCheckpoint", NewRecoveryObject("HostCheckpoint"));
                SetField(mod, "availableHostCheckpoint", null);
                SetField(mod, "settlementFinalized", true);
                Invoke("TickHostCheckpoints", 0f);
                Check(GetModField("pendingHostCheckpoint") == null,
                    "a finalized run cannot publish an unfinished first checkpoint afterward");
            }
            catch (Exception error) { Check(false, "host checkpoint guard fixture: " + error); }
            finally
            {
                SetField(gm, "m_loadingLevel", loading);
                native.CurrentInputState = input;
                foreach (KeyValuePair<string, Hashtable> pair in maps)
                {
                    IDictionary map = PickupMap(pair.Key);
                    map.Clear();
                    foreach (DictionaryEntry entry in pair.Value) map[entry.Key] = entry.Value;
                }
                foreach (KeyValuePair<FieldInfo, object> pair in fields) pair.Key.SetValue(mod, pair.Value);
                SetField(GetModField("localVitals"), "sequence", sequence);
            }
        }
    }

    private static Guid ReadTestGuid(byte[] bytes, int offset)
    {
        byte[] value = new byte[16];
        Array.Copy(bytes, offset, value, 0, 16);
        return new Guid(value);
    }
}
