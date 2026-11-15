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
        private static int checks, failures;
        private static void Check(bool condition, string detail)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + "journal-schema: " + detail);
        }
        private static bool IsCompletePacket(byte[] packet)
        { throw new NotSupportedException("Pending world drops are outside the empty-ledger schema fixture."); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { throw new NotSupportedException("Pending world drops are outside the empty-ledger schema fixture."); }
        private static PickupState ReadPickupMessage(byte[] packet, out int identifier, out Vector2 position)
        { throw new NotSupportedException("Pending world drops are outside the empty-ledger schema fixture."); }

        private static void Schema()
        {
            ClientRecoveryJournal journal = new ClientRecoveryJournal {
                identity = new Guid("11111111-1111-1111-1111-111111111111"),
                host = new Guid("22222222-2222-2222-2222-222222222222"),
                incomeBranch = new Guid("33333333-3333-3333-3333-333333333333"),
                slot = 1, epoch = 3, floor = 4, nextDrop = 1, nativeSaveSlot = SaveManager.SaveSlot.A,
                address = "127.0.0.1:7777", position = new Vector2(30, 0),
                inventory = new RecoveryInventory { health = 3, currency = 85 },
                vitals = new PlayerVitals { sequence = 1, health = 3, maximum = 3, hitboxSize = new Vector2(1, 1) },
                npcTransactions = NpcTradeCodec.Empty(), jail = new NpcJailRecovery { held = 1 } };
            journal.jail.unlocked.Add(42);
            journal.jail.flags.Add(GungeonFlags.GUNSLING_KING_RESCUED_FROM_CELL);
            journal.jail.npcs.Add(new NpcJailFsmRecovery { position = new Vector2(10, 0),
                fsm = "Jail FSM", mode = "modeComplete", talked = true, hasTalked = true });
            journal.gunslingTasks.Add(new NpcGunslingTask { source = 10, target = 30,
                phase = NpcGunslingPhase.Paid, challenge = GunslingChallengeType.NO_DAMAGE });
            byte[][] files = { PackLegacy12(2, EncodeLegacy12(journal)), PackLegacy13(2, EncodeLegacy13(journal)),
                PackRecoveryFile(2, EncodeClientJournal(journal)) };
            for (int index = 0; index < files.Length; index++)
            {
                Check(BitConverter.ToUInt16(files[index], 4) == 12 + index, "actual writer version " + (12 + index));
                ClientRecoveryJournal decoded = DecodeClientJournal(UnpackRecoveryFile(2, files[index]));
                Check(decoded != null, "current decoder accepts actual format " + (12 + index));
                if (decoded == null) continue;
                ValidateClientJournal(decoded);
                Check(decoded.inventory.currency == 85 && decoded.vitals.hitboxSize.x == 1 && VitalsRecordSize == 104,
                    "real inventory, 104-byte vitals and validation preserve legal public payload");
                Check(NpcTradeCodec.Decode(decoded.npcTransactions).Count == 0 && decoded.npcTransactions.Length >= 4,
                    "actual trade codec preserves legal empty nested ledger");
                Check(index == 0 ? decoded.jail == null : decoded.jail.held == 1 && decoded.jail.unlocked.Contains(42)
                    && decoded.jail.npcs[0].hasTalked, "jail absent in12, present in13/14");
                Check(index == 2 ? decoded.gunslingTasks.Count == 1 && decoded.gunslingTasks[0].target == 30
                    : decoded.gunslingTasks.Count == 0, "legacy absence stays unknown;14 preserves task");
            }
            journal.gunslingTasks.Clear();
            journal.inventory.guns.Add(new RecoveryEquipment { state = new PickupState { pickupId = 31, kind = 1, flags = 16 } });
            byte[] pickup = EncodePickupState(journal.inventory.guns[0].state);
            Check(pickup.Length >= 31 && DecodePickupState(pickup, 0, pickup.Length) != null, "real pickup codec encodes supplied gun fields");
            foreach (byte[] payload in new[] { EncodeLegacy12(journal), EncodeLegacy13(journal), EncodeClientJournal(journal) })
            {
                ClientRecoveryJournal unknown = DecodeClientJournal(payload);
                Check(unknown != null && unknown.gunslingTasks.Count == 0 && unknown.inventory.guns[0].state.flags == 16,
                    "real MinusOne inventory and permanent flags never manufacture a task");
            }
            journal.gunslingTasks.Add(new NpcGunslingTask { source = 10, target = 30, phase = NpcGunslingPhase.Active,
                challenge = GunslingChallengeType.SPECIFIC_GUN, gunPrefab = 31, gunIndex = 0, kingMode = "modeQuest" });
            ClientRecoveryJournal bound = DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, EncodeClientJournal(journal))));
            Check(bound != null && bound.gunslingTasks[0].gunIndex == 0 && bound.inventory.guns[0].state.pickupId == 31,
                "new14 task binds actual inventory codec entry after the jail tail");
            byte[] host = PackRecoveryFile(1, new byte[] { 1 });
            Check(HostCheckpointFormat == 14 && UnpackRecoveryFile(1, host) != null, "HCP14 framing unchanged");
            foreach (ushort version in new ushort[] { 12, 13 })
            {
                byte[] invalid = (byte[])host.Clone(); BitConverter.GetBytes(version).CopyTo(invalid, 4);
                Check(UnpackRecoveryFile(1, invalid) == null, "client compatibility exception excludes host " + version);
            }
        }

        public static int Main()
        {
            int errors = 0;
            try { Schema(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR journal-schema: " + error); }
            Console.WriteLine("NPC-GUNSLING-TASK cases=1 checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
