using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int cases, checks, failures, errors;
        private static string scenario;

        private static void Check(bool condition, string detail)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + scenario + ": " + detail);
        }

        private static ClientRecoveryJournal Journal()
        {
            ClientRecoveryJournal journal = new ClientRecoveryJournal {
                identity = new Guid("11111111-1111-1111-1111-111111111111"),
                host = new Guid("22222222-2222-2222-2222-222222222222"),
                incomeBranch = new Guid("33333333-3333-3333-3333-333333333333"),
                slot = 1, epoch = 3, floor = 4, nextDrop = 1, nativeSaveSlot = SaveManager.SaveSlot.C,
                address = "127.0.0.1:7777", position = new Vector2(30, 2), hitSequence = 19,
                incomeCommit = 23, incomeCumulative = 74,
                inventory = new RecoveryInventory { health = 2, currency = 85, selectedGun = 1 },
                vitals = new PlayerVitals { sequence = 7, health = 2, maximum = 3,
                    deaths = 2, hitboxSize = new Vector2(1, 1), equipText = "31,251,572" },
                npcTransactions = NpcTradeCodec.Empty() };
            journal.inventory.guns.Add(new RecoveryEquipment { state = new PickupState {
                pickupId = 31, kind = 1, flags = 16, ammo = 9, clip = 3 } });
            journal.inventory.guns.Add(new RecoveryEquipment { state = new PickupState {
                pickupId = 251, kind = 1, ammo = 2, clip = 2 } });
            journal.inventory.passives.Add(new RecoveryEquipment { state = new PickupState { pickupId = 572, kind = 2 } });
            journal.grants.Add(41);
            return journal;
        }

        private static void AddJail(ClientRecoveryJournal journal)
        {
            journal.jail = new NpcJailRecovery { held = 1 };
            journal.jail.unlocked.Add(42);
            journal.jail.flags.Add(GungeonFlags.GUNSLING_KING_RESCUED_FROM_CELL);
            journal.jail.npcs.Add(new NpcJailFsmRecovery { position = new Vector2(10, 0),
                fsm = "Jail FSM", mode = "modeComplete", talked = true, hasTalked = true });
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

        private static byte[] EquipmentBytes(RecoveryEquipment equipment)
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                WriteRecoveryEquipment(writer, new List<RecoveryEquipment> { equipment }, 1);
                return stream.ToArray();
            }
        }

        private static void AddTrade(ClientRecoveryJournal journal)
        {
            NpcTrade trade = new NpcTrade { id = new Guid("44444444-4444-4444-4444-444444444444"),
                host = journal.host, participant = journal.identity, branch = journal.incomeBranch,
                service = new Guid("55555555-5555-5555-5555-555555555555"), epoch = journal.epoch,
                floor = journal.floor, kind = 3, x = 12, y = 8 };
            trade.payments.Add(new NpcTradePayment { id = new Guid("66666666-6666-6666-6666-666666666666"),
                equipment = EquipmentBytes(journal.inventory.guns[0]), inventoryIndex = 0,
                stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting });
            journal.npcTransactions = NpcTradeCodec.Encode(new List<NpcTrade> { trade });
        }

        private static void AddContributions(ClientRecoveryJournal journal)
        {
            journal.npcContributions.Add(new NpcContribution {
                id = new Guid("77777777-7777-7777-7777-777777777777"), participant = journal.identity,
                operation = new Guid("88888888-8888-8888-8888-888888888888"),
                epoch = journal.epoch, originEpoch = 2, floor = journal.floor, service = 2,
                debit = NpcDebitEvidence.Removed, inventoryIndex = -1, position = new Vector2(15, 8),
                equipment = journal.inventory.guns[0], requestedId = 29, rewardId = 29,
                rewardEvidence = NpcRewardEvidence.Returned,
                rewardEquipment = new RecoveryEquipment { state = new PickupState { pickupId = 29, kind = 1, ammo = 73, clip = 4 } } });
        }

        private static NpcShopRecovery Shop()
        {
            NpcShopRecovery shop = new NpcShopRecovery { personal = new NpcShopPersonal {
                stealChance = 0.25f, stolen = 2, empty = true, thief = true, ratKeyPaid = 45,
                ratSeed = 17, beetleChance = 0.5f, beetleUsedChance = 2, metBeetle = true, beetleActive = true } };
            foreach (bool initial in new[] { false, true })
            {
                NpcShopState state = new NpcShopState { position = new Vector2(70, 8), kind = 0, state = 2,
                    purchased = initial ? 0 : 1, stolen = 1, hits = 2, firstTypeCount = 1, stealChance = 0.25f,
                    hitTimer = 1.5f, teleportTimer = 2.5f, spriteHeight = 0.75f, clipTime = 0.125f,
                    interactableTimer = 4.5f, entered = true, firstTime = initial, caught = true,
                    preventTeleport = true, interactable = true, suppressEvents = true, fsmEnabled = true,
                    bodyEnabled = true, catActive = true, talked = true, presentationOwned = true, fortune = true,
                    behavior = true, animator = true, spriteAnimator = true, animationPlaying = true,
                    forceNonInteractable = true, mode = initial ? "modeBegin" : "modeAngry", clip = "gun_idle",
                    animationFrame = 3, bello = new NpcShopBelloState { betrayed = !initial,
                        idleAnimation = "gun_idle", idleChat = "angry_chat", idleChatStopper = "stop_chat",
                        purchaseAnimation = "buy_idle", purchaseChat = "buy_chat", talkAnimation = "talk_idle" } };
                state.slots.Add(new NpcShopSlot { position = new Vector2(71, 9), pickup = 67, index = 0,
                    price = 30, overridePrice = 25, stealFlag = (int)GungeonFlags.SHOP_KEY_ACTIVE,
                    facing = 0, currency = 0, acquired = !initial, sign = true, locked = true,
                    hasOverride = true, setsFlag = true, noDiscounts = true });
                if (initial) shop.initial.Add(state); else shop.shops.Add(state);
            }
            return shop;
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

        private static void AddGames(ClientRecoveryJournal journal)
        {
            foreach (NpcWinchesterPhase phase in new[] { NpcWinchesterPhase.Paid, NpcWinchesterPhase.Playing,
                NpcWinchesterPhase.Waiting, NpcWinchesterPhase.Reward, NpcWinchesterPhase.Finished })
            {
                NpcWinchesterGame game = new NpcWinchesterGame {
                    source = 100 + (int)phase, phase = phase, gunIndex = phase == NpcWinchesterPhase.Playing ? 1 : -1,
                    ammo = 2, bounces = phase == NpcWinchesterPhase.Playing ? 2 : 3, shots = 4,
                    hits = 2, score = 2, targetMask = 5, rewardStep = phase == NpcWinchesterPhase.Reward ? 2 : -1,
                    rewardRemaining = phase == NpcWinchesterPhase.Reward ? 0.5f : 0,
                    waitingRemaining = phase == NpcWinchesterPhase.Waiting ? 3.25f : 0,
                    mode = phase == NpcWinchesterPhase.Paid ? "modeBegin" : phase == NpcWinchesterPhase.Finished ? "modeComplete" : "modeGame",
                    silent = phase == NpcWinchesterPhase.Waiting, shouldSpawnChest = phase == NpcWinchesterPhase.Reward,
                    victoryText = "win_one", victoryText2 = "win_two", victoryAnim = "win_idle" };
                if (phase == NpcWinchesterPhase.Reward)
                {
                    game.rewardChest = new NpcWinchesterChest { spawned = true, open = true, template = 2,
                        presenting = true, position = new Vector3(18, 9, 0), rainbow = true, secretRevealed = true,
                        preventFuse = true, forceDropForRainbow = true, rainbowHighFirst = true, identifier = 1,
                        chestType = 2, magnificence = 0.75f, spewedContents = 1, contentIds = new List<int> { 67 },
                        forceContentIds = new List<int> { 68 } };
                    game.rewardChest.ground.Add(new NpcWinchesterChestItem { state = new PickupState {
                        pickupId = 69, kind = 1, ammo = 4, clip = 2 }, position = new Vector3(19, 10, 0), mimic = true,
                        ignoredByRat = true, clearIgnoredByRatOnPickup = true });
                }
                journal.npcWinchesterGames.Add(game);
            }
            NpcWinchesterGame waiting = journal.npcWinchesterGames.Find(game =>
                game.phase == NpcWinchesterPhase.Waiting);
            waiting.shotsInFlight.Add(new NpcWinchesterShot {
                gunIndex = -1, bounces = 2, last = false, position = new Vector3(21.25f, 7.5f, -0.125f),
                direction = new Vector2(0.8f, -0.6f), speed = 17.5f, distance = 4.25f, rotation = 36.87f,
                range = 80f });
            waiting.shotsInFlight.Add(new NpcWinchesterShot {
                gunIndex = 1, bounces = 0, last = true, position = new Vector3(22.75f, 8.125f, 0f),
                direction = new Vector2(-0.6f, 0.8f), speed = 9f, distance = 2.75f, rotation = 126.87f,
                range = 80f });
        }

        private static ClientRecoveryJournal ReadFile(byte[] file, int version)
        {
            Check(file.Length > 44 && BitConverter.ToUInt16(file, 4) == version && file[6] == 2,
                "actual writer framing version " + version);
            byte[] payload = UnpackRecoveryFile(2, file);
            bool accepted = payload != null;
            Check(version == 15 ? !accepted : accepted, "current framing accepts actual format " + version);
            if (payload == null) return null;
            ClientRecoveryJournal decoded = DecodeClientJournal(payload);
            Check(decoded != null, "current decoder accepts actual format " + version);
            if (decoded == null) return null;
            ValidateClientJournal(decoded);
            Check(decoded.nativeSaveSlot == SaveManager.SaveSlot.C && decoded.epoch == 3 && decoded.floor == 4
                && decoded.incomeCommit == 23 && decoded.incomeCumulative == 74 && decoded.hitSequence == 19
                && decoded.grants.Contains(41), "identity and income cut survive");
            Check(decoded.inventory.currency == 85 && decoded.inventory.selectedGun == 1 && decoded.inventory.guns.Count == 2
                && decoded.inventory.guns[0].state.pickupId == 31 && decoded.inventory.guns[0].state.flags == 16
                && decoded.inventory.guns[0].state.ammo == 9 && decoded.inventory.guns[1].state.pickupId == 251
                && decoded.inventory.guns[1].state.ammo == 2 && decoded.inventory.guns[1].state.clip == 2,
                "real inventory preserves both supplied guns");
            Check(VitalsRecordSize == 104 && decoded.vitals.health == 2 && decoded.vitals.deaths == 2
                && decoded.vitals.sequence == 7 && decoded.inventory.passives[0].state.pickupId == 572,
                "vitals and passive inventory survive");
            return decoded;
        }

        private static void CheckServices(ClientRecoveryJournal journal, int version, bool populated)
        {
            Check(journal.npcContributions.Count == (populated ? 1 : 0), "contribution count retained");
            if (populated && journal.npcContributions.Count == 1)
            {
                NpcContribution reward = journal.npcContributions[0];
                Check(reward.rewardEvidence == NpcRewardEvidence.Returned && reward.rewardEquipment != null
                    && reward.rewardEquipment.state.pickupId == 29 && reward.rewardEquipment.state.ammo == 73
                    && reward.rewardEquipment.state.clip == 4 && reward.participant == journal.identity
                    && reward.debit == NpcDebitEvidence.Removed && reward.inventoryIndex == -1,
                    "nonempty returned reward equipment retained");
            }
            List<NpcTrade> trades = NpcTradeCodec.Decode(journal.npcTransactions);
            Check(trades.Count == (populated ? 1 : 0), "nested trade count retained");
            if (populated && trades.Count == 1)
            {
                Check(trades[0].participant == journal.identity && trades[0].epoch == journal.epoch
                    && trades[0].payments.Count == 1 && trades[0].payments[0].stage == NpcTradePaymentStage.Reserved,
                    "trade owner and payment retained");
                using (BinaryReader reader = new BinaryReader(new MemoryStream(trades[0].payments[0].equipment)))
                {
                    List<RecoveryEquipment> equipment = new List<RecoveryEquipment>();
                    ReadRecoveryEquipment(reader, equipment, 1, 128);
                    Check(equipment.Count == 1 && equipment[0].state.pickupId == 31 && equipment[0].state.ammo == 9
                        && reader.BaseStream.Position == reader.BaseStream.Length, "nested payment uses real equipment codec");
                }
            }
            Check(!populated || version == 12 ? journal.jail == null : journal.jail != null
                && journal.jail.held == 1 && journal.jail.unlocked.Contains(42) && journal.jail.npcs.Count == 1
                && journal.jail.npcs[0].talked && journal.jail.npcs[0].mode == "modeComplete"
                && journal.jail.flags.Contains(GungeonFlags.GUNSLING_KING_RESCUED_FROM_CELL), "jail presence and data retained");
            bool tasks = populated && version >= 14;
            Check(journal.gunslingTasks.Count == (tasks ? 2 : 0), "Gunsling count retained");
            if (tasks && journal.gunslingTasks.Count == 2)
                Check(journal.gunslingTasks[0].gunIndex == 0 && journal.gunslingTasks[0].gunPrefab == 31
                    && journal.gunslingTasks[0].phase == NpcGunslingPhase.Active && journal.gunslingTasks[0].target == 30
                    && journal.gunslingTasks[1].rewardSteps == 3 && journal.gunslingTasks[1].groundState != null
                    && journal.gunslingTasks[1].groundState.pickupId == 558 && journal.gunslingTasks[1].groundPosition.x == 41,
                    "Gunsling task and nonempty ground reward retained");
            bool ox = populated && version >= 15;
            Check(ox ? journal.ox != null && journal.ox.Revision == 7 && journal.ox.Stage == 4
                && journal.ox.Requested == 3 && journal.ox.Flags == 9 && journal.ox.Arm.State == 4
                && journal.ox.Arm.X == 12.5f && journal.ox.Balloons.Enemy == 12 && journal.ox.Balloons.Y == 23.5f
                : journal.ox == null, "Ox live and terminal sources retained");
            bool shop = populated && version >= 15;
            Check(shop ? journal.shop != null : journal.shop == null, "shop presence retained");
            if (shop && journal.shop != null)
            {
                Check(journal.shop.personal.stealChance == 0.25f && journal.shop.personal.stolen == 2
                    && journal.shop.personal.ratKeyPaid == 45 && journal.shop.personal.ratSeed == 17
                    && journal.shop.personal.beetleChance == 0.5f && journal.shop.personal.beetleActive,
                    "personal shop data retained");
                Check(journal.shop.shops.Count == 1 && journal.shop.initial.Count == 1, "shop and initial counts retained");
                if (journal.shop.shops.Count != 1 || journal.shop.initial.Count != 1) return;
                NpcShopState state = journal.shop.shops[0], initial = journal.shop.initial[0];
                Check(state.mode == "modeAngry" && state.clip == "gun_idle" && state.purchased == 1
                    && state.hitTimer == 1.5f && state.clipTime == 0.125f && state.animationFrame == 3
                    && state.fsmEnabled && state.forceNonInteractable && state.bello != null && state.bello.betrayed
                    && state.bello.idleAnimation == "gun_idle" && state.bello.idleChat == "angry_chat"
                    && state.bello.idleChatStopper == "stop_chat" && state.bello.purchaseAnimation == "buy_idle"
                    && state.bello.purchaseChat == "buy_chat" && state.bello.talkAnimation == "talk_idle",
                    "shop FSM Bello strings and animation retained");
                Check(state.slots.Count == 1 && state.slots[0].pickup == 67 && state.slots[0].acquired
                    && state.slots[0].hasOverride && state.slots[0].overridePrice == 25 && state.slots[0].noDiscounts
                    && initial.mode == "modeBegin" && initial.purchased == 0 && initial.slots.Count == 1
                    && !initial.slots[0].acquired, "nonempty shelf and distinct initial state retained");
            }
        }

        private static void Legacy(int version, bool populated)
        {
            byte[] file = version == 12 ? EtgMultiplayerLegacy12.EtgMultiplayerPlugin.HistoricalFile(populated)
                : version == 13 ? EtgMultiplayerLegacy13.EtgMultiplayerPlugin.HistoricalFile(populated)
                : version == 14 ? EtgMultiplayerLegacy14.EtgMultiplayerPlugin.HistoricalFile(populated)
                : version == 15 ? EtgMultiplayerLegacy15.EtgMultiplayerPlugin.HistoricalFile(populated)
                : EtgMultiplayerLegacy16.EtgMultiplayerPlugin.HistoricalFile(populated);
            ClientRecoveryJournal decoded = ReadFile(file, version);
            if (decoded == null) return;
            CheckServices(decoded, version, populated);
            Check(decoded.npcWinchesterGames.Count == 0, "historical writer has no Winchester section");
            if (version == 16 && populated)
                Check(decoded.gunSoul != null && decoded.gunSoul.waiting
                    && decoded.gunSoul.pendingCursedMaximum == 2
                    && decoded.gunSoul.personalSequence == 7,
                    "actual CJ16 writer retains its GunSoul tail");
            if (version == 16 && populated)
                Check(decoded.shop != null, "actual CJ16 writer retains its shop tail");
            if (version == 15)
                Check(decoded.gunSoul == null, "actual CJ15 writer has no GunSoul tail");
        }

        private static ClientRecoveryJournal CurrentJournal(bool services, bool games, bool gunSoul = false)
        {
            ClientRecoveryJournal journal = Journal();
            if (gunSoul) journal.gunSoul = GunSoulProgress();
            if (services)
            {
                AddContributions(journal); AddTrade(journal); AddJail(journal); AddTasks(journal);
                journal.ox = OxProgress(); journal.shop = Shop(); journal.gunSoul = GunSoulProgress();
            }
            if (games) AddGames(journal);
            return journal;
        }

        private static void CheckGunSoul(ClientRecoveryJournal decoded)
        {
            Check(decoded.gunSoul != null && decoded.gunSoul.waiting && decoded.gunSoul.pendingCursedMaximum == 2
                && decoded.gunSoul.hollow && decoded.gunSoul.cursedMaximum == 1.5f && decoded.gunSoul.personalSequence == 7,
                "GunSoul waiting, cap and personal sequence retained");
            if (decoded.gunSoul == null) return;
            GunSoulRecovery saved = decoded.gunSoul;
            Check(saved.piles.Count == 1 && saved.piles[0].id == 3 && saved.piles[0].currency == 21
                && saved.piles[0].position.x == 30.5f && saved.piles[0].position.y == 6.5f
                && saved.piles[0].passives.Count == 1 && saved.piles[0].passives[0].state.pickupId == 489,
                "GunSoul private pile retained");
            Check(saved.bonfires.Count == 1 && saved.lastBonfire == 0 && saved.bonfireSequence == 9
                && saved.bonfirePending && saved.pendingBonfireRoom.x == 10, "GunSoul bonfire retained");
        }

        private static void Current(bool services, bool games)
        {
            ClientRecoveryJournal expected = CurrentJournal(services, games, true);
            ClientRecoveryJournal decoded = ReadFile(PackRecoveryFile(2, EncodeClientJournal(expected)), 17);
            if (decoded == null) return;
            CheckServices(decoded, 17, services);
            CheckGunSoul(decoded);
            Check(decoded.npcWinchesterGames.Count == expected.npcWinchesterGames.Count,
                "Winchester nonempty tail retained");
            if (decoded.npcWinchesterGames.Count != expected.npcWinchesterGames.Count) return;
            for (int index = 0; index < expected.npcWinchesterGames.Count; index++)
            {
                NpcWinchesterGame before = expected.npcWinchesterGames[index], after = decoded.npcWinchesterGames[index];
                Check(after.source == before.source && after.phase == before.phase && after.gunIndex == before.gunIndex
                    && after.ammo == before.ammo && after.bounces == before.bounces && after.shots == before.shots
                    && after.hits == before.hits && after.score == before.score && after.targetMask == before.targetMask
                    && after.rewardStep == before.rewardStep && after.rewardRemaining == before.rewardRemaining
                    && after.mode == before.mode && after.silent == before.silent && after.shouldSpawnChest == before.shouldSpawnChest
                    && after.victoryText == before.victoryText && after.victoryText2 == before.victoryText2
                    && after.victoryAnim == before.victoryAnim, "Winchester phase fields retained " + before.phase);
                Check(after.waitingRemaining == before.waitingRemaining,
                    "Winchester waiting remainder retained " + before.phase);
                if (before.phase == NpcWinchesterPhase.Reward)
                    Check(after.rewardChest != null && after.rewardChest.template == 2
                        && after.rewardChest.contentIds.Count == 1 && after.rewardChest.contentIds[0] == 67
                        && after.rewardChest.forceContentIds.Count == 1 && after.rewardChest.forceContentIds[0] == 68
                        && after.rewardChest.ground.Count == 1 && after.rewardChest.ground[0].state.pickupId == 69
                        && after.rewardChest.ground[0].position.x == 19,
                        "Winchester nonempty reward chest retained");
                if (before.phase == NpcWinchesterPhase.Waiting)
                {
                    Check(after.shotsInFlight.Count == 2, "nonempty Winchester shots retained");
                    if (after.shotsInFlight.Count != 2) continue;
                    for (int shotIndex = 0; shotIndex < 2; shotIndex++)
                    {
                        NpcWinchesterShot shot = before.shotsInFlight[shotIndex];
                        NpcWinchesterShot decodedShot = after.shotsInFlight[shotIndex];
                        Check(decodedShot.gunIndex == shot.gunIndex && decodedShot.bounces == shot.bounces
                            && decodedShot.last == shot.last && decodedShot.position.x == shot.position.x
                            && decodedShot.position.y == shot.position.y && decodedShot.position.z == shot.position.z
                            && decodedShot.direction.x == shot.direction.x && decodedShot.direction.y == shot.direction.y
                            && decodedShot.speed == shot.speed && decodedShot.distance == shot.distance
                            && decodedShot.rotation == shot.rotation && decodedShot.range == shot.range,
                            "Winchester shot fields retained " + shotIndex);
                    }
                }
            }
        }

        private static void Framing()
        {
            byte[] payload = EncodeClientJournal(CurrentJournal(true, true, true));
            byte[] frame = PackRecoveryFile(2, payload);
            Check(ClientJournalFormat == 17, "current journal format is17");
            Check(UnpackRecoveryFile(1, frame) == null && UnpackRecoveryFile(2, PackRecoveryFile(1, payload)) == null,
                "client and host framing stay separate");
            byte[] host = PackRecoveryFile(1, new byte[] { 1 });
            Check(HostCheckpointFormat == 15 && BitConverter.ToUInt16(host, 4) == 15
                && UnpackRecoveryFile(1, host) != null, "HCP15 framing accepted with opaque payload");
            Check(UnpackRecoveryFile(2, null) == null, "null frame rejected");
            bool rejected = true;
            for (int size = 0; size < frame.Length; size++)
            {
                byte[] truncated = new byte[size]; Array.Copy(frame, truncated, size);
                if (UnpackRecoveryFile(2, truncated) != null) { rejected = false; break; }
            }
            Check(rejected, "every truncated frame rejected");
            foreach (int offset in new[] { 0, 4, 6, 7, 8, 12, frame.Length - 1 })
            {
                byte[] changed = (byte[])frame.Clone(); changed[offset] ^= 0x40;
                Check(UnpackRecoveryFile(2, changed) == null, "corrupt frame rejected offset " + offset);
            }
            byte[] suffix = new byte[frame.Length + 1]; Array.Copy(frame, suffix, frame.Length);
            Check(UnpackRecoveryFile(2, suffix) == null, "trailing frame byte rejected");
            byte[] extraPayload = new byte[payload.Length + 1]; Array.Copy(payload, extraPayload, payload.Length);
            Check(DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, extraPayload))) == null,
                "valid framing does not hide unexpected payload suffix");
            byte[] section;
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            { WriteNpcWinchesterGames(writer, CurrentJournal(true, true, true).npcWinchesterGames); section = stream.ToArray(); }
            int start = payload.Length - section.Length;
            rejected = true;
            for (int size = start + 1; size < payload.Length; size++)
            {
                byte[] truncated = new byte[size]; Array.Copy(payload, truncated, size);
                if (DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, truncated))) != null)
                { rejected = false; break; }
            }
            Check(rejected, "truncated Winchester fields rejected with valid framing");
            byte[] shotSection;
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                WriteNpcWinchesterShots(writer,
                    CurrentJournal(true, true, true).npcWinchesterGames[2].shotsInFlight);
                shotSection = stream.ToArray();
            }
            Check(shotSection.Length == 4 + 2 * 45, "nonempty shot section uses strict 45-byte records");
            int shotStart = payload.Length - shotSection.Length;
            int recordStart = shotStart + 4;
            byte[] aboveLimit = new byte[payload.Length + 252 * 45];
            Array.Copy(payload, aboveLimit, shotStart);
            Array.Copy(BitConverter.GetBytes(252), 0, aboveLimit, shotStart, 4);
            for (int index = 0; index < 252; index++)
                Array.Copy(shotSection, 4, aboveLimit, shotStart + 4 + index * 45, 45);
            Check(DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, aboveLimit))) == null,
                "shot count above 251 rejected");
            byte[] wrongCount = new byte[payload.Length - 45];
            Array.Copy(payload, 0, wrongCount, 0, shotStart);
            Array.Copy(payload, recordStart, wrongCount, recordStart, 45);
            Array.Copy(payload, recordStart + 90, wrongCount, recordStart + 45,
                payload.Length - (recordStart + 90));
            Check(DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, wrongCount))) == null,
                "shot count smaller than section rejected");
            rejected = true;
            for (int size = shotStart + 1; size < payload.Length; size++)
            {
                byte[] truncated = new byte[size]; Array.Copy(payload, truncated, size);
                if (DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, truncated))) != null)
                { rejected = false; break; }
            }
            Check(rejected, "truncated Winchester shots rejected with valid framing");
        }

        private static void InvalidRecords()
        {
            ClientRecoveryJournal journal = CurrentJournal(true, true, true);
            journal.npcWinchesterGames[1].targetMask = 1;
            Check(DecodeClientJournal(EncodeClientJournal(journal)) == null, "inconsistent target mask rejected");
            journal = CurrentJournal(true, true);
            journal.npcWinchesterGames[1].gunIndex = 0;
            Check(DecodeClientJournal(EncodeClientJournal(journal)) == null, "wrong Winchester gun binding rejected");
            journal = CurrentJournal(true, true);
            journal.npcWinchesterGames[1].source = journal.npcWinchesterGames[0].source;
            Check(DecodeClientJournal(EncodeClientJournal(journal)) == null, "duplicate Winchester room rejected");
            foreach (float remaining in new[] { -0.25f, 5.25f, float.NaN, float.PositiveInfinity })
            {
                journal = CurrentJournal(true, true);
                journal.npcWinchesterGames[2].waitingRemaining = remaining;
                ClientRecoveryJournal invalid = DecodeClientJournal(EncodeClientJournal(journal));
                Check(invalid == null || invalid.npcWinchesterGames.Count == 0,
                    "invalid Winchester waiting remainder rejected");
            }
            journal = CurrentJournal(true, true);
            journal.npcWinchesterGames[2].shotsInFlight[1].last = false;
            journal.npcWinchesterGames[2].shotsInFlight[0].last = true;
            ClientRecoveryJournal swapped = DecodeClientJournal(EncodeClientJournal(journal));
            Check(swapped != null && swapped.npcWinchesterGames.Count > 2
                && swapped.npcWinchesterGames[2].shotsInFlight.Count > 1
                && swapped.npcWinchesterGames[2].shotsInFlight[0].last
                && !swapped.npcWinchesterGames[2].shotsInFlight[1].last,
                "one relocated last shot accepted without order assumption");
            journal = CurrentJournal(true, true);
            journal.npcWinchesterGames[2].shotsInFlight[0].last = true;
            ClientRecoveryJournal multipleLast = DecodeClientJournal(EncodeClientJournal(journal));
            Check(multipleLast == null || multipleLast.npcWinchesterGames.Count == 0,
                "multiple last shots rejected");
            journal = CurrentJournal(true, true);
            journal.npcWinchesterGames[2].shotsInFlight[0].gunIndex = -2;
            ClientRecoveryJournal invalidShot = DecodeClientJournal(EncodeClientJournal(journal));
            Check(invalidShot == null || invalidShot.npcWinchesterGames.Count == 0, "invalid shot gun index rejected");
            foreach (int bounces in new[] { -1, 11 })
            {
                journal = CurrentJournal(true, true);
                journal.npcWinchesterGames[2].shotsInFlight[0].bounces = bounces;
                invalidShot = DecodeClientJournal(EncodeClientJournal(journal));
                Check(invalidShot == null || invalidShot.npcWinchesterGames.Count == 0, "invalid shot bounces rejected");
            }
            foreach (float speed in new[] { -0.25f, float.NaN, float.PositiveInfinity })
            {
                journal = CurrentJournal(true, true);
                journal.npcWinchesterGames[2].shotsInFlight[0].speed = speed;
                invalidShot = DecodeClientJournal(EncodeClientJournal(journal));
                Check(invalidShot == null || invalidShot.npcWinchesterGames.Count == 0, "invalid shot speed rejected");
            }
            foreach (float distance in new[] { -0.25f, float.NaN, float.PositiveInfinity })
            {
                journal = CurrentJournal(true, true);
                journal.npcWinchesterGames[2].shotsInFlight[0].distance = distance;
                invalidShot = DecodeClientJournal(EncodeClientJournal(journal));
                Check(invalidShot == null || invalidShot.npcWinchesterGames.Count == 0, "invalid shot distance rejected");
            }
            foreach (float rotation in new[] { float.NaN, float.PositiveInfinity })
            {
                journal = CurrentJournal(true, true);
                journal.npcWinchesterGames[2].shotsInFlight[0].rotation = rotation;
                invalidShot = DecodeClientJournal(EncodeClientJournal(journal));
                Check(invalidShot == null || invalidShot.npcWinchesterGames.Count == 0, "invalid shot rotation rejected");
            }
            foreach (float range in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                journal = CurrentJournal(true, true);
                journal.npcWinchesterGames[2].shotsInFlight[0].range = range;
                invalidShot = DecodeClientJournal(EncodeClientJournal(journal));
                Check(invalidShot == null || invalidShot.npcWinchesterGames.Count == 0, "invalid shot range rejected");
            }
            journal = CurrentJournal(true, true);
            journal.npcWinchesterGames[2].shotsInFlight[0].position.x = float.NaN;
            invalidShot = DecodeClientJournal(EncodeClientJournal(journal));
            Check(invalidShot == null || invalidShot.npcWinchesterGames.Count == 0, "invalid shot position rejected");
            journal = CurrentJournal(true, true);
            journal.npcWinchesterGames[2].shotsInFlight[0].direction.y = float.PositiveInfinity;
            invalidShot = DecodeClientJournal(EncodeClientJournal(journal));
            Check(invalidShot == null || invalidShot.npcWinchesterGames.Count == 0, "invalid shot direction rejected");
        }

        private static void ColdDatabase()
        {
            byte[] file = PackRecoveryFile(2, EncodeClientJournal(CurrentJournal(true, true, true)));
            PickupObjectDatabase.Cold = true;
            int previousLookups = PickupObjectDatabase.Lookups;
            ClientRecoveryJournal decoded = DecodeClientJournal(UnpackRecoveryFile(2, file));
            Check(PickupObjectDatabase.Lookups == previousLookups, "cold database decoder performs no lookups");
            Check(decoded != null && decoded.npcWinchesterGames.Count == 5,
                "cold database accepts populated journal with chest contents and ground item");
            if (decoded != null) { CheckServices(decoded, 17, true); CheckGunSoul(decoded); }
        }

        private static void ChestGroundFlags()
        {
            ClientRecoveryJournal expected = CurrentJournal(false, true, false);
            NpcWinchesterChest chest = expected.npcWinchesterGames[3].rewardChest;
            chest.ground.Clear();
            foreach (bool ignored in new[] { false, true })
                foreach (bool clearOnPickup in new[] { false, true })
                    chest.ground.Add(new NpcWinchesterChestItem {
                        state = new PickupState { pickupId = 69, kind = 1, ammo = 4, clip = 2 },
                        position = new Vector3(19, 10, 0), ignoredByRat = ignored,
                        clearIgnoredByRatOnPickup = clearOnPickup });
            ClientRecoveryJournal decoded = DecodeClientJournal(UnpackRecoveryFile(2,
                PackRecoveryFile(2, EncodeClientJournal(expected))));
            Check(decoded != null && decoded.npcWinchesterGames.Count == 5
                && decoded.npcWinchesterGames[3].rewardChest != null
                && decoded.npcWinchesterGames[3].rewardChest.ground.Count == 4,
                "four independent rat flag combinations retained");
            if (decoded == null || decoded.npcWinchesterGames.Count != 5
                || decoded.npcWinchesterGames[3].rewardChest == null
                || decoded.npcWinchesterGames[3].rewardChest.ground.Count != 4) return;
            for (int index = 0; index < chest.ground.Count; index++)
            {
                NpcWinchesterChestItem actual = decoded.npcWinchesterGames[3].rewardChest.ground[index];
                Check(actual.ignoredByRat == chest.ground[index].ignoredByRat,
                    "ground ignoredByRat retained combination " + index);
                Check(actual.clearIgnoredByRatOnPickup == chest.ground[index].clearIgnoredByRatOnPickup,
                    "ground clearIgnoredByRatOnPickup retained combination " + index);
            }
        }

        private static void Run(string name, Action action)
        {
            cases++; scenario = "journal17-" + name;
            try { action(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + scenario + ": " + error); }
        }

        public static int Main()
        {
            foreach (int version in new[] { 12, 13, 14, 15, 16 })
            {
                int selected = version;
                Run("legacy" + selected + "-empty", delegate { Legacy(selected, false); });
                Run("legacy" + selected + "-mixed", delegate { Legacy(selected, true); });
            }
            Run("empty", delegate { Current(false, false); });
            Run("services-only", delegate { Current(true, false); });
            Run("winchester-only", delegate { Current(false, true); });
            Run("mixed", delegate { Current(true, true); });
            Run("gunsoul-without-winchester", delegate {
                byte[] file = PackRecoveryFile(2, EncodeClientJournal(CurrentJournal(false, false, true)));
                ClientRecoveryJournal decoded = ReadFile(file, 17);
                if (decoded == null) return;
                CheckGunSoul(decoded);
                Check(decoded.npcWinchesterGames.Count == 0, "GunSoul-only journal has no Winchester tail");
            });
            Run("framing", Framing);
            Run("invalid-records", InvalidRecords);
            Run("cold-database", ColdDatabase);
            Run("chest-ground-rat-flags", ChestGroundFlags);
            Console.WriteLine("NPC-WINCHESTER-SCHEMA cases=" + cases + " checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
