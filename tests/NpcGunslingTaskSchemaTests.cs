using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
    public static class Time { public static float unscaledTime; }
}
public class PlayMakerFSM { }
public class PickupObject { }
public class Gun : PickupObject { }
public class PlayerStats { public enum StatType { Health } }
public class StatModifier
{
    public enum ModifyMethod { ADDITIVE, MULTIPLICATIVE }
    public PlayerStats.StatType statToBoost;
    public ModifyMethod modifyType;
    public float amount;
}
public static class SaveManager { public enum SaveSlot { A, B, C, D } }

namespace EtgMultiplayer
{
    public enum SteamJoinTarget { Invalid, IpAddress, SteamLobbyId }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcGunPayment { }
        private static int cases, checks, failures, errors;
        private static string scenario;
        private static void Check(bool condition, string detail)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + scenario + ": " + detail);
        }
        private static bool IsCompletePacket(byte[] packet)
        { throw new NotSupportedException("Pending world drops are outside the empty-ledger schema fixture."); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { throw new NotSupportedException("Pending world drops are outside the empty-ledger schema fixture."); }
        private static PickupState ReadPickupMessage(byte[] packet, out int identifier, out Vector2 position)
        { throw new NotSupportedException("Pending world drops are outside the empty-ledger schema fixture."); }

        private static ClientRecoveryJournal Journal()
        {
            ClientRecoveryJournal journal = new ClientRecoveryJournal {
                identity = new Guid("11111111-1111-1111-1111-111111111111"),
                host = new Guid("22222222-2222-2222-2222-222222222222"),
                incomeBranch = new Guid("33333333-3333-3333-3333-333333333333"),
                slot = 1, epoch = 3, floor = 4, nextDrop = 1, nativeSaveSlot = SaveManager.SaveSlot.A,
                address = "127.0.0.1:7777", position = new Vector2(30, 0),
                inventory = new RecoveryInventory { health = 0, currency = 85 },
                vitals = new PlayerVitals { sequence = 7, health = 0, maximum = 3, flags = 5,
                    deaths = 2, hitboxSize = new Vector2(1, 1), equipText = "31,572" },
                npcTransactions = NpcTradeCodec.Empty(), jail = new NpcJailRecovery { held = 1 } };
            journal.jail.unlocked.Add(42);
            journal.jail.flags.Add(GungeonFlags.GUNSLING_KING_RESCUED_FROM_CELL);
            journal.jail.npcs.Add(new NpcJailFsmRecovery { position = new Vector2(10, 0),
                fsm = "Jail FSM", mode = "modeComplete", talked = true, hasTalked = true });
            journal.inventory.guns.Add(new RecoveryEquipment { state = new PickupState {
                pickupId = 31, kind = 1, flags = 16, ammo = 9, clip = 3 } });
            journal.inventory.passives.Add(new RecoveryEquipment { state = new PickupState { pickupId = 572, kind = 2 } });
            return journal;
        }

        private static void AddTasks(ClientRecoveryJournal journal)
        {
            journal.gunslingTasks.Add(new NpcGunslingTask { source = 10, target = 30, phase = NpcGunslingPhase.Active,
                challenge = GunslingChallengeType.SPECIFIC_GUN, gunPrefab = 31, gunIndex = 0, kingMode = "modeQuest" });
            journal.gunslingTasks.Add(new NpcGunslingTask { source = 40, target = 60, phase = NpcGunslingPhase.Succeeded,
                challenge = GunslingChallengeType.NO_DAMAGE, kingMode = "modeComplete", rewardSteps = 3,
                groundState = new PickupState { pickupId = 558, kind = 3 }, groundPosition = new Vector2(41, 2) });
        }

        private static NpcOxProgress OxProgress()
        {
            return new NpcOxProgress { Revision = 7, Stage = 4, Flags = NpcOxSourceWire.Seen | NpcOxSourceWire.Eligible,
                Requested = 3, Taken = 0,
                Arm = new NpcOxSource { State = NpcOxSourceWire.SourceGone, Enemy = 11, X = 12.5f, Y = 13.5f },
                Balloons = new NpcOxSource { State = 3, Enemy = 12, X = 22.5f, Y = 23.5f } };
        }

        private static void AddTrade(ClientRecoveryJournal journal)
        {
            byte[] equipment;
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                WriteRecoveryEquipment(writer, journal.inventory.guns, 1);
                equipment = stream.ToArray();
            }
            NpcTrade trade = new NpcTrade { id = new Guid("44444444-4444-4444-4444-444444444444"),
                host = journal.host, participant = journal.identity, branch = journal.incomeBranch,
                service = new Guid("55555555-5555-5555-5555-555555555555"), epoch = journal.epoch, floor = journal.floor, kind = 1 };
            trade.payments.Add(new NpcTradePayment { id = new Guid("66666666-6666-6666-6666-666666666666"),
                equipment = equipment, inventoryIndex = 0, stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting });
            journal.npcTransactions = NpcTradeCodec.Encode(new List<NpcTrade> { trade });
        }

        private static ClientRecoveryJournal ReadFile(byte[] file, int version, int tradeCount)
        {
            Check(BitConverter.ToUInt16(file, 4) == version && file[6] == 2, "actual writer framing version " + version);
            byte[] payload = UnpackRecoveryFile(2, file);
            Check(payload != null, "current framing accepts actual format " + version);
            ClientRecoveryJournal decoded = DecodeClientJournal(payload);
            Check(decoded != null, "current decoder accepts actual format " + version);
            if (decoded == null) return null;
            ValidateClientJournal(decoded);
            Check(decoded.inventory.currency == 85 && decoded.inventory.guns.Count == 1
                && decoded.inventory.guns[0].state.pickupId == 31 && decoded.inventory.guns[0].state.flags == 16
                && decoded.inventory.guns[0].state.ammo == 9 && decoded.inventory.guns[0].state.clip == 3,
                "real inventory and pickup codecs preserve supplied gun");
            Check(VitalsRecordSize == 104 && decoded.vitals.flags == (version >= 14 ? 5 : 1) && decoded.vitals.health == 0
                && decoded.vitals.deaths == 2 && decoded.vitals.sequence == 7 && decoded.vitals.hitboxSize.x == 1
                && decoded.inventory.passives.Count == 1 && decoded.inventory.passives[0].state.pickupId == 572,
                "Clone inventory and saved life flags survive");
            List<NpcTrade> trades = NpcTradeCodec.Decode(decoded.npcTransactions);
            Check(trades.Count == tradeCount && decoded.npcTransactions.Length >= 4, "real nested trade codec preserves count");
            if (tradeCount != 0)
            {
                Check(trades[0].participant == decoded.identity && trades[0].epoch == decoded.epoch
                    && trades[0].payments[0].stage == NpcTradePaymentStage.Reserved, "nonempty trade owner and payment retained");
                using (BinaryReader reader = new BinaryReader(new MemoryStream(trades[0].payments[0].equipment)))
                {
                    List<RecoveryEquipment> equipment = new List<RecoveryEquipment>();
                    ReadRecoveryEquipment(reader, equipment, 1, 128);
                    Check(equipment.Count == 1 && equipment[0].state.pickupId == 31
                        && reader.BaseStream.Position == reader.BaseStream.Length, "nested payment contains real equipment codec");
                }
            }
            Check(version == 12 ? decoded.jail == null : decoded.jail != null && decoded.jail.held == 1
                && decoded.jail.unlocked.Contains(42) && decoded.jail.flags.Contains(GungeonFlags.GUNSLING_KING_RESCUED_FROM_CELL)
                && decoded.jail.npcs.Count == 1 && decoded.jail.npcs[0].mode == "modeComplete"
                && decoded.jail.npcs[0].talked && decoded.jail.npcs[0].hasTalked, "jail absent in12 and preserved after trade in13/14/15");
            return decoded;
        }

        private static void CheckTasks(ClientRecoveryJournal journal, bool present)
        {
            Check(journal.gunslingTasks.Count == (present ? 2 : 0), "task count is explicit; MinusOne and jail flags infer nothing");
            if (!present || journal.gunslingTasks.Count != 2) return;
            NpcGunslingTask active = journal.gunslingTasks[0], reward = journal.gunslingTasks[1];
            Check(active.source == 10 && active.target == 30 && active.phase == NpcGunslingPhase.Active
                && active.challenge == GunslingChallengeType.SPECIFIC_GUN && active.kingMode == "modeQuest"
                && active.gunPrefab == 31 && active.gunIndex == 0, "task binds actual supplied gun after jail");
            Check(reward.source == 40 && reward.target == 60 && reward.phase == NpcGunslingPhase.Succeeded
                && reward.kingMode == "modeComplete" && reward.rewardSteps == 3 && reward.groundState != null
                && reward.groundState.pickupId == 558 && reward.groundState.kind == 3
                && reward.groundPosition.x == 41 && reward.groundPosition.y == 2, "pending ground reward and completed steps survive");
        }

        private static void Legacy(int version, bool tasks)
        {
            ClientRecoveryJournal journal = Journal();
            if (version < 14) journal.vitals.flags = 1;
            if (tasks) AddTasks(journal);
            journal.ox = OxProgress();
            if (version != 12) AddTrade(journal);
            byte[] payload = version == 12 ? EncodeLegacy12(journal)
                : version == 13 ? EncodeLegacy13(journal) : EncodeLegacy14(journal);
            byte[] file = version == 12 ? PackLegacy12(2, payload)
                : version == 13 ? PackLegacy13(2, payload) : PackLegacy14(2, payload);
            if (version == 14 && !tasks)
                Check(payload.Length == EncodeLegacy13(journal).Length, "historical14 empty task omits its entire section");
            ClientRecoveryJournal decoded = ReadFile(file, version, version == 12 ? 0 : 1);
            if (decoded == null) return;
            CheckTasks(decoded, version == 14 && tasks);
            Check(decoded.ox == null, "legacy Ox remains unknown despite current input progress");
        }

        private static void Current(bool tasks, bool ox)
        {
            ClientRecoveryJournal journal = Journal();
            if (tasks) AddTasks(journal);
            if (ox) journal.ox = OxProgress();
            AddTrade(journal);
            byte[] payload = EncodeClientJournal(journal);
            int taskOffset = EncodeLegacy13(journal).Length;
            Check(payload.Length >= taskOffset + 13 && BitConverter.ToInt32(payload, taskOffset) == 0x47534b31
                && BitConverter.ToInt32(payload, taskOffset + 4) == journal.gunslingTasks.Count,
                "current15 task tag/count follows trade and nonempty jail");
            if (!tasks)
                Check(payload.Length == taskOffset + 8 + (ox ? 37 : 5)
                    && BitConverter.ToInt32(payload, taskOffset + 8) == NpcOxSourceWire.JournalTag,
                    "empty task occupies eight bytes before Ox presence");
            ClientRecoveryJournal decoded = ReadFile(PackRecoveryFile(2, payload), 15, 1);
            if (decoded == null) return;
            CheckTasks(decoded, tasks);
            Check(ox ? decoded.ox != null : decoded.ox == null, "Ox presence retained after task section");
            if (ox && decoded.ox != null)
                Check(decoded.ox.Revision == 7 && decoded.ox.Stage == 4 && decoded.ox.Flags == 9
                    && decoded.ox.Requested == 3 && decoded.ox.Taken == 0
                    && decoded.ox.Arm.State == NpcOxSourceWire.SourceGone && decoded.ox.Arm.Enemy == 11
                    && decoded.ox.Arm.X == 12.5f && decoded.ox.Arm.Y == 13.5f
                    && decoded.ox.Balloons.State == 3 && decoded.ox.Balloons.Enemy == 12
                    && decoded.ox.Balloons.X == 22.5f && decoded.ox.Balloons.Y == 23.5f,
                    "Ox stage, terminal source and live source survive together");
        }

        private static void Framing()
        {
            byte[] host = PackRecoveryFile(1, new byte[] { 1 });
            Check(HostCheckpointFormat == 14 && BitConverter.ToUInt16(host, 4) == 14
                && UnpackRecoveryFile(1, host) != null, "HCP14 framing unchanged; host payload is opaque here");
            ClientRecoveryJournal journal = Journal();
            foreach (byte[] file in new[] { PackLegacy12(2, EncodeLegacy12(journal)), PackLegacy13(2, EncodeLegacy13(journal)),
                PackLegacy14(2, EncodeLegacy14(journal)), PackRecoveryFile(2, EncodeClientJournal(journal)) })
                Check(UnpackRecoveryFile(1, file) == null, "client frames are not host checkpoints");
        }

        private static void Run(string name, Action action)
        {
            cases++; scenario = "journal15-" + name;
            try { action(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + scenario + ": " + error); }
        }

        public static int Main()
        {
            Run("legacy12", delegate { Legacy(12, true); });
            Run("legacy13", delegate { Legacy(13, true); });
            Run("legacy14-empty", delegate { Legacy(14, false); });
            Run("legacy14-task", delegate { Legacy(14, true); });
            Run("empty-null", delegate { Current(false, false); });
            Run("empty-ox", delegate { Current(false, true); });
            Run("task-null", delegate { Current(true, false); });
            Run("task-ox", delegate { Current(true, true); });
            Run("framing", Framing);
            Console.WriteLine("NPC-GUNSLING-TASK cases=" + cases + " checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
