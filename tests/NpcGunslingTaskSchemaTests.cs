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
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
    public static class Time { public static float unscaledTime; }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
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
    public bool isMeatBunBuff;
}
public static class SaveManager { public enum SaveSlot { A, B, C, D } }

namespace EtgMultiplayer
{
    public enum SteamJoinTarget { Invalid, IpAddress, SteamLobbyId }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcGunPayment { }
        private sealed class NpcWinchesterGame { }
        private sealed class NpcShopRecovery { }
        private static void WriteNpcWinchesterGames(BinaryWriter writer, List<NpcWinchesterGame> games)
        {
            if (games.Count != 0) throw new NotSupportedException("Winchester games are outside the schema fixture.");
            writer.Write(0x574e4332); writer.Write(0);
        }
        private static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader reader, RecoveryInventory inventory)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcWinchesterGame>();
            if (reader.ReadInt32() != 0x574e4332 || reader.ReadInt32() != 0)
                throw new NotSupportedException("Winchester games are outside the schema fixture.");
            return new List<NpcWinchesterGame>();
        }
        private static void WriteNpcShopRecovery(BinaryWriter writer, NpcShopRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("Schema fixture supports only the null shop presence byte.");
            writer.Write(false);
        }
        private static NpcShopRecovery ReadNpcShopRecovery(BinaryReader reader)
        {
            if (ReadCheckpointBool(reader)) throw new NotSupportedException("Nonempty shop codec is outside this schema fixture.");
            return null;
        }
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

        private static GunSoulRecovery GunSoulProgress()
        {
            GunSoulRecovery saved = new GunSoulRecovery {
                waiting = true, pendingCursedMaximum = 2, hollow = true, cursedMaximum = 1.5f,
                lastBonfire = 0, bonfireSequence = 9, bonfirePending = true,
                pendingBonfireRoom = new IntVector2(10, 20), personalSequence = 7 };
            GunSoulPileRecovery pile = new GunSoulPileRecovery {
                id = 3, currency = 21, position = new Vector3(30.5f, 6.5f, -0.1f) };
            pile.passives.Add(new RecoveryEquipment { state = new PickupState { pickupId = 489, kind = 2 } });
            saved.piles.Add(pile);
            saved.bonfiredRooms.Add(new IntVector2(10, 20));
            saved.bonfires.Add(new GunSoulBonfireRecovery { pickupId = 489,
                room = new IntVector2(10, 20), position = new Vector3(15.5f, 25.5f, -0.1f) });
            return saved;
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
                && decoded.jail.npcs[0].talked && decoded.jail.npcs[0].hasTalked, "jail absent in12 and preserved after trade in13/14/16/17");
            Check(decoded.shop == null, "schema scope: only null shop presence, no nonempty shop codec claim");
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
            journal.gunSoul = GunSoulProgress();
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
            Check(decoded.gunSoul == null, "actual legacy writer ends before GunSoul; current reader defaults to null at EOF");
        }

        private static void Current(bool tasks, bool ox, bool gunSoul)
        {
            ClientRecoveryJournal journal = Journal();
            if (tasks) AddTasks(journal);
            if (ox) journal.ox = OxProgress();
            if (gunSoul) journal.gunSoul = GunSoulProgress();
            AddTrade(journal);
            byte[] payload = EncodeClientJournal(journal);
            int taskOffset = EncodeLegacy13(journal).Length;
            int gunSoulOffset = EncodeLegacy15(journal).Length;
            Check(payload.Length >= taskOffset + 13 && BitConverter.ToInt32(payload, taskOffset) == 0x47534b31
                && BitConverter.ToInt32(payload, taskOffset + 4) == journal.gunslingTasks.Count,
                "current17 task tag/count follows trade and nonempty jail");
            if (!tasks)
                Check(gunSoulOffset == taskOffset + 8 + (ox ? 37 : 5)
                    && BitConverter.ToInt32(payload, taskOffset + 8) == NpcOxSourceWire.JournalTag,
                    "empty task occupies eight bytes before Ox presence");
            int oxOffset = gunSoulOffset - (ox ? 37 : 5);
            bool oxTagPresent = payload.Length >= oxOffset + 4
                && BitConverter.ToInt32(payload, oxOffset) == NpcOxSourceWire.JournalTag;
            Check(oxTagPresent, "Ox tag separates GSK from GunSoul tail");
            if (oxTagPresent) using (BinaryReader reader = new BinaryReader(new MemoryStream(payload)))
            {
                reader.BaseStream.Position = gunSoulOffset;
                Check((ReadGunSoulRecovery(reader) != null) == gunSoul, "real GunSoul tail follows actual legacy15 GSK/Ox prefix");
                Check(reader.BaseStream.Position == payload.Length - 9 && !reader.ReadBoolean()
                    && reader.ReadInt32() == 0x574e4332 && reader.ReadInt32() == 0
                    && reader.BaseStream.Position == reader.BaseStream.Length,
                    "null shop and empty Winchester tail follow the complete GunSoul tail");
            }
            ClientRecoveryJournal decoded = ReadFile(PackRecoveryFile(2, payload), 17, 1);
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
            Check(gunSoul ? decoded.gunSoul != null : decoded.gunSoul == null, "GunSoul presence survives beside GSK/Ox");
            if (gunSoul && decoded.gunSoul != null)
            {
                GunSoulRecovery saved = decoded.gunSoul;
                Check(saved.waiting && saved.pendingCursedMaximum == 2 && saved.hollow && saved.cursedMaximum == 1.5f
                    && saved.personalSequence == 7, "GunSoul waiting, pending cap, hollow, cap and personal sequence survive");
                Check(saved.piles.Count == 1 && saved.piles[0].id == 3 && saved.piles[0].currency == 21
                    && saved.piles[0].position.x == 30.5f && saved.piles[0].position.y == 6.5f && saved.piles[0].position.z == -0.1f
                    && saved.piles[0].passives.Count == 1 && saved.piles[0].passives[0].state.pickupId == 489
                    && saved.piles[0].passives[0].state.kind == 2, "private pile retains position, money and real passive equipment codec");
                Check(saved.bonfiredRooms.Count == 1 && saved.bonfiredRooms[0].x == 10 && saved.bonfiredRooms[0].y == 20
                    && saved.bonfires.Count == 1 && saved.bonfires[0].pickupId == 489
                    && saved.bonfires[0].room.x == 10 && saved.bonfires[0].room.y == 20
                    && saved.bonfires[0].position.x == 15.5f && saved.bonfires[0].position.y == 25.5f
                    && saved.bonfires[0].position.z == -0.1f && saved.lastBonfire == 0 && saved.bonfireSequence == 9
                    && saved.bonfirePending && saved.pendingBonfireRoom.x == 10 && saved.pendingBonfireRoom.y == 20,
                    "bonfire room, latest index and pending notification survive beside GSK/Ox");
            }
            if (tasks && ox && gunSoul)
            {
                byte[] truncated = new byte[payload.Length - 2];
                Array.Copy(payload, truncated, truncated.Length);
                Check(DecodeClientJournal(truncated) == null, "truncated GunSoul and Winchester tails are rejected");
                byte[] suffix = new byte[payload.Length + 1];
                Array.Copy(payload, suffix, payload.Length);
                Check(DecodeClientJournal(suffix) == null, "suffix after GunSoul and Winchester tails is rejected");
            }
        }

        private static void Framing()
        {
            byte[] host = PackRecoveryFile(1, new byte[] { 1 });
            Check(HostCheckpointFormat == 16 && BitConverter.ToUInt16(host, 4) == 16
                && UnpackRecoveryFile(1, host) != null, "HCP16 framing accepted; host payload is opaque here");
            byte[] oldHost = PackLegacy15(1, new byte[] { 1 });
            Check(BitConverter.ToUInt16(oldHost, 4) == 14 && UnpackRecoveryFile(1, oldHost) == null,
                "actual historical HCP14 framing is rejected; no old host payload compatibility claim");
            ClientRecoveryJournal journal = Journal();
            AddTasks(journal);
            journal.ox = OxProgress();
            AddTrade(journal);
            byte[] oldClient = PackLegacy15(2, EncodeLegacy15(journal));
            Check(BitConverter.ToUInt16(oldClient, 4) == 15 && UnpackRecoveryFile(2, oldClient) == null,
                "actual CJ15 writer and framing are explicitly rejected");
            foreach (byte[] file in new[] { PackLegacy12(2, EncodeLegacy12(journal)), PackLegacy13(2, EncodeLegacy13(journal)),
                PackLegacy14(2, EncodeLegacy14(journal)), oldClient, PackRecoveryFile(2, EncodeClientJournal(journal)) })
                Check(UnpackRecoveryFile(1, file) == null, "client frames are not host checkpoints");
        }

        private static void WorldCursor()
        {
            ClientRecoveryJournal journal = Journal();
            AddTasks(journal);
            AddTrade(journal);
            journal.ox = OxProgress();
            journal.gunSoul = GunSoulProgress();
            journal.gunSoulWorldSequence = 9;
            byte[] legacy = EncodeLegacy17(journal);
            ClientRecoveryJournal old = ReadFile(PackLegacy17(2, legacy), 17, 1);
            Check(old != null && !old.gunSoulWorldSequence.HasValue && old.gunSoul.personalSequence == 7,
                "actual previous CJ17 writer omits team cursor while retaining personal sequence");
            if (old != null) CheckTasks(old, true);
            foreach (uint sequence in new[] { 0u, 9u, uint.MaxValue })
            {
                journal.gunSoulWorldSequence = sequence;
                byte[] payload = EncodeClientJournal(journal);
                Check(payload.Length == legacy.Length + 4 && BitConverter.ToUInt32(payload, legacy.Length) == sequence,
                    "optional team cursor occupies exactly four bytes after the previous CJ17 payload");
                ClientRecoveryJournal decoded = ReadFile(PackRecoveryFile(2, payload), 17, 1);
                Check(decoded != null && decoded.gunSoulWorldSequence.HasValue
                    && decoded.gunSoulWorldSequence.Value == sequence && decoded.gunSoul.personalSequence == 7
                    && decoded.ox != null && decoded.ox.Arm.State == NpcOxSourceWire.SourceGone,
                    "team cursor survives independently beside personal GunSoul and terminal Ox state");
                if (decoded != null) CheckTasks(decoded, true);
                for (int cut = 1; cut <= 3; cut++)
                {
                    byte[] truncated = new byte[payload.Length - cut];
                    Array.Copy(payload, truncated, truncated.Length);
                    Check(DecodeClientJournal(truncated) == null, "partial team cursor is rejected at cut " + cut);
                }
                byte[] extra = new byte[payload.Length + 1];
                Array.Copy(payload, extra, payload.Length);
                Check(DecodeClientJournal(extra) == null, "extra byte after team cursor is rejected");
                if (payload.Length == legacy.Length + 4)
                {
                    byte[] removed = new byte[payload.Length - 4];
                    Array.Copy(payload, removed, removed.Length);
                    ClientRecoveryJournal absent = DecodeClientJournal(removed);
                    Check(absent != null && !absent.gunSoulWorldSequence.HasValue
                        && absent.gunSoul.personalSequence == 7 && absent.gunslingTasks.Count == 2,
                        "removing the complete optional cursor preserves existing NPC and personal state");
                }
            }
            journal.gunSoulWorldSequence = null;
            byte[] withoutCursor = EncodeClientJournal(journal);
            ClientRecoveryJournal unknown = ReadFile(PackRecoveryFile(2, withoutCursor), 17, 1);
            Check(withoutCursor.Length == legacy.Length && unknown != null && !unknown.gunSoulWorldSequence.HasValue,
                "current writer preserves unknown team cursor without writing an explicit zero");
        }

        private static void Run(string name, Action action)
        {
            cases++; scenario = "journal17-" + name;
            try { action(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + scenario + ": " + error); }
        }

        public static int Main()
        {
            Run("legacy12", delegate { Legacy(12, true); });
            Run("legacy13", delegate { Legacy(13, true); });
            Run("legacy14-empty", delegate { Legacy(14, false); });
            Run("legacy14-task", delegate { Legacy(14, true); });
            Run("empty-no-ox-gunsoul", delegate { Current(false, false, true); });
            Run("empty-ox-gunsoul", delegate { Current(false, true, true); });
            Run("task-no-ox-gunsoul", delegate { Current(true, false, true); });
            Run("task-ox-gunsoul", delegate { Current(true, true, true); });
            Run("task-ox-null-gunsoul", delegate { Current(true, true, false); });
            Run("framing", Framing);
            Run("world-cursor", WorldCursor);
            Console.WriteLine("NPC-GUNSLING-TASK cases=" + cases + " checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
