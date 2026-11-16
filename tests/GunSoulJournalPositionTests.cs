using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void GunSoulJournalPosition(string scenario)
        {
            EtgMultiplayerPlugin before = new EtgMultiplayerPlugin();
            Shop(before, BaseShopController.AdditionalShopType.GOOP, new[] { 101 });
            before.gunSoulCompletedSequence = 4;
            before.localDowned = true;
            before.localGunSoulWaiting = true;
            before.localVitals.deaths = 2;
            PlayerController original = GameManager.Instance.PrimaryPlayer;
            original.healthHaver.ForceSetCurrentHealth(0f);
            Vector3 savedPosition = original.transform.position;
            byte[] saved = Save(before);
            ClientRecoveryJournal decoded = DecodeClientJournal(UnpackRecoveryFile(2, saved));
            Check(decoded.gunSoulWorldSequence == 4 && decoded.gunSoul.personalSequence == 0,
                "world cursor roundtrips independently of personal revival");
            if (scenario == "legacy")
            {
                decoded.gunSoulWorldSequence = null;
                saved = PackRecoveryFile(2, EncodeClientJournal(decoded));
                Check(!DecodeClientJournal(UnpackRecoveryFile(2, saved)).gunSoulWorldSequence.HasValue,
                    "legacy payload without the optional tail remains readable");
            }
            BaseShopController shop;
            EtgMultiplayerPlugin restored = Restart(before, saved, BaseShopController.AdditionalShopType.GOOP,
                new[] { 102 }, out shop, finish: false);
            restored.coopLives[restored.mySlot] = new CoopLife { identity = restored.participantId };
            restored.localDowned = true;
            restored.localGunSoulWaiting = true;
            GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
            bool own = scenario == "own-later" || scenario == "own-latest" || scenario == "pending";
            GunSoulResetWire.Frame other = new GunSoulResetWire.Frame {
                sequence = scenario == "consumed" ? 4u : 6u, participant = Guid.NewGuid(),
                deaths = 2, members = scenario == "nonmember" ? (byte)1 : (byte)3, cellX = 30, cellY = 1 };
            restored.gunSoulRecoveryResults.Add(other);
            if (own)
            {
                restored.gunSoulRecoveryResults.Add(new GunSoulResetWire.Frame {
                    sequence = scenario == "own-latest" ? 7u : 5u, participant = restored.participantId,
                    deaths = 2, members = 3, cellX = 20, cellY = 1 });
            }
            if (scenario == "cross-floor")
            {
                restored.pendingClientJournal.floor--;
                restored.clientRecoveryInventoryPrepared = true;
                restored.clientInventoryPreparation = new ClientInventoryPreparation {
                    player = GameManager.Instance.PrimaryPlayer, journal = restored.pendingClientJournal };
            }
            restored.gunSoulRevivalReady = scenario != "pending";
            restored.world.FinishLoading();
            restored.TickClientRecovery(.1f);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (scenario == "pending")
            {
                Check(restored.recoveryHandshakes == 0 && player.recoveryMoves == 0
                    && restored.gunSoulWorldOnlineStartSequence == 4,
                    "pending personal revival neither moves to the later result nor acknowledges");
                restored.gunSoulRevivalReady = true;
                restored.TickClientRecovery(1f);
            }
            bool moves = scenario == "other" || scenario == "own-later" || scenario == "pending";
            if (moves)
            {
                Check(player.transform.position.x == 30.5f && player.transform.position.y == 1.5f
                    && player.transform.position.z == -.1f && player.recoveryMoves == 1
                    && GameManager.Instance.MainCameraController.recoveryMoves == 1,
                    "latest member world result replaces the old journal position");
                Check(restored.gunSoulWorldOnlineStartSequence == 6 && restored.recoveryHandshakes == 1
                    && restored.recoveryHandshakePositions[0].x == 30.5f
                    && restored.recoveryHandshakePositions[0].y == 1.5f,
                    "world movement completes before the first handshake");
                if (!own) Check(restored.localDowned && restored.localGunSoulWaiting
                    && restored.clientGunSoulRecoverySequence == 0 && player.healthHaver.IsDead,
                    "unselected world movement does not revive or consume waiting");
                player.transform.position = new Vector3(35, 2, -.1f);
                restored.TickClientRecovery(1f);
                Check(player.transform.position.x == 35 && player.recoveryMoves == 1,
                    "handshake retry does not repeat a consumed movement");
                if (!own)
                {
                    restored.gunSoulCompletedSequence = 6;
                    restored.clientRecoveryRequired = false;
                    restored.ClientRecoveryBlocked = false;
                    byte[] resaved = Save(restored);
                    EtgMultiplayerPlugin second = Restart(restored, resaved, BaseShopController.AdditionalShopType.GOOP,
                        new[] { 103 }, out shop, finish: false);
                    second.coopLives[second.mySlot] = new CoopLife { identity = second.participantId };
                    second.gunSoulRecoveryResults.Add(other);
                    second.world.FinishLoading();
                    second.TickClientRecovery(.1f);
                    Check(GameManager.Instance.PrimaryPlayer.transform.position.x == 35
                        && GameManager.Instance.PrimaryPlayer.recoveryMoves == 0 && second.recoveryHandshakes == 1,
                        "resaved journal does not replay the previous team movement on another restart");
                }
            }
            else if (scenario == "own-latest")
            {
                Check(player.transform.position.x == 20.5f && player.recoveryMoves == 0
                    && restored.gunSoulWorldOnlineStartSequence == 7 && restored.clientGunSoulRecoverySequence == 7,
                    "latest personal result owns its landing without a second warp");
            }
            else if (scenario != "cross-floor")
            {
                Check(player.transform.position.x == savedPosition.x && player.transform.position.y == savedPosition.y
                    && player.recoveryMoves == 0 && restored.recoveryHandshakes == 1,
                    "consumed nonmember or unknown legacy history preserves the saved position");
            }
            else Check(player.recoveryMoves == 0 && restored.recoveryHandshakes == 1,
                "a new floor never applies the previous journal world position");
            Check(restored.recoveryError == "", "position recovery has no product error");
        }

        private static void GunSoulJournalTail()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Shop(plugin, BaseShopController.AdditionalShopType.GOOP, new[] { 101 });
            plugin.gunSoulCompletedSequence = 9;
            ClientRecoveryJournal journal = plugin.CaptureClientJournal();
            byte[] current = EncodeClientJournal(journal);
            byte[] legacy = new byte[current.Length - 4];
            Array.Copy(current, legacy, legacy.Length);
            Check(DecodeClientJournal(legacy) != null && !DecodeClientJournal(legacy).gunSoulWorldSequence.HasValue,
                "actual tail removal retains the original journal prefix");
            for (int cut = 1; cut <= 3; cut++)
            {
                byte[] truncated = new byte[current.Length - cut];
                Array.Copy(current, truncated, truncated.Length);
                Check(DecodeClientJournal(truncated) == null, "truncated world cursor rejected " + cut);
            }
            byte[] extra = new byte[current.Length + 1];
            Array.Copy(current, extra, current.Length);
            Check(DecodeClientJournal(extra) == null, "unexpected suffix remains rejected");
        }

        private static void RunGunSoulJournalPositionCases()
        {
            foreach (string scenario in new[] { "other", "own-later", "own-latest", "pending", "consumed", "nonmember", "legacy", "cross-floor" })
            {
                string selected = scenario;
                Run("gunsoul-position-" + selected, () => GunSoulJournalPosition(selected));
            }
            Run("gunsoul-position-codec", GunSoulJournalTail);
        }
    }
}
