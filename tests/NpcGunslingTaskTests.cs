using System;
using System.Linq;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int cases, checks, failures, errors;
        private static string currentCase;
        private PlayMakerFSM fixtureKing, fixtureServant;
        private RoomHandler fixtureSource, fixtureTarget, fixtureOriginal;

        private static void Check(bool condition, string detail)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + currentCase + ": " + detail);
        }

        private static void Run(string name, Action action)
        {
            if (errors != 0) return;
            cases++; currentCase = name;
            try { action(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + ": " + error); }
        }

        private static PlayerController Player(string name)
        {
            PlayerController player = new GameObject(name).AddComponent<PlayerController>();
            player.inventory.player = player;
            return player;
        }

        private static FsmState State(string name, params FsmStateAction[] actions)
        { return new FsmState { Name = name, Actions = actions }; }

        private static SetMode Mode(string value, bool jump = false)
        { return new SetMode { mode = value, jumpToMode = jump }; }

        private PlayMakerFSM Machine(string name, FsmState[] states)
        {
            GameObject owner = new GameObject(name);
            TalkDoerLite talker = owner.AddComponent<TalkDoerLite>();
            talker.room = fixtureSource;
            PlayMakerFSM machine = owner.AddComponent<PlayMakerFSM>();
            machine.Fsm = new Fsm { FsmComponent = machine, States = states };
            talker.playmakerFsms = new[] { machine };
            machine.FsmVariables.GetFsmString("currentMode").Value = "modeBegin";
            foreach (FsmState state in states)
            {
                state.Fsm = machine.Fsm;
                foreach (FsmStateAction action in state.Actions) { action.Init(state); action.Awake(); }
            }
            machine.Fsm.SetState("Idle");
            return machine;
        }

        private static EtgMultiplayerPlugin Fresh()
        {
            UnityEngine.Object.objects.Clear();
            PickupObjectDatabase.items.Clear();
            FixtureCounters.dialogues = FixtureCounters.gunGrants = FixtureCounters.rewardRolls = FixtureCounters.itemGrants = FixtureCounters.notes = 0;
            GameManager.Instance = new GameManager();
            PlayerController player = Player("current player");
            GameManager.Instance.PrimaryPlayer = player;
            GameManager.Instance.AllPlayers = new[] { player };
            ChallengeManager.Instance = new ChallengeManager();
            ChallengeManager.ChallengeModeType = ChallengeModeType.None;
            foreach (int identifier in new[] { 31, 40 })
            {
                Gun gun = new GameObject("gun" + identifier).AddComponent<Gun>();
                gun.PickupObjectId = identifier;
                gun.encounterTrackable.journalData.name = "gun" + identifier;
                PickupObjectDatabase.items.Add(identifier, gun);
            }
            PlayerItem item = new GameObject("reward").AddComponent<PlayerItem>();
            item.PickupObjectId = 600;
            PickupObjectDatabase.items.Add(600, item);
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            plugin.fixtureSource = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(10, 0) }, distanceFromEntrance = 2 };
            plugin.fixtureOriginal = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(20, 0) },
                distanceFromEntrance = 1, visibility = RoomHandler.VisibilityStatus.VISITED, enemies = false };
            plugin.fixtureTarget = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(30, 0) }, distanceFromEntrance = 3 };
            plugin.fixtureSource.injectionTarget = plugin.fixtureOriginal;
            plugin.fixtureSource.connectedRooms.Add(plugin.fixtureTarget);
            GameManager.Instance.Dungeon.data.rooms.AddRange(new[] { plugin.fixtureSource, plugin.fixtureOriginal, plugin.fixtureTarget });
            plugin.networkRooms.Add(30, new object());
            player.CurrentRoom = plugin.fixtureTarget;
            CheckGunslingChallengeComplete checker = new CheckGunslingChallengeComplete {
                SuccessEvent = new FsmEvent("challengeSucceed"), FailEvent = new FsmEvent("challengeFail") };
            plugin.fixtureKing = plugin.Machine("NPC_GunslingKing(Clone)", new[] {
                State("Idle", new EndConversation()), State("Mode Switchboard", new ModeSwitchboard()),
                State("Greeting", new CheckTargetRoomComplete()),
                State("Question Specific Gun", new SelectGunslingGun()), State("Give Gun", new SpawnGunslingGun()),
                State("Accepted", new DialogueBox(), new TakeConsumable { amount = 15f }),
                State("Begin Quest", new EndConversation(), Mode("modeQuest", true)), State("Wait For Quest Complete", checker),
                State("Succeed", Mode("modeSucceed")),
                State("You are a failure", new ChangeSaveStat { stat = TrackedStats.GUNSLING_KING_CHALLENGES_FAILED, statChange = 1f }, Mode("modeFail")),
                State("Inform Reward and Complete 2", Mode("modeComplete")), State("Outro Fail", Mode("modeCompleteFail")) });
            plugin.fixtureKing.Fsm.transitions.Add("modeQuest", "Wait For Quest Complete");
            plugin.fixtureKing.Fsm.transitions.Add("challengeSucceed", "Succeed");
            plugin.fixtureKing.Fsm.transitions.Add("challengeFail", "You are a failure");
            plugin.fixtureServant = plugin.Machine("NPC_Manservantes(Clone)", new[] {
                State("Idle", new EndConversation()), State("Mode Switchboard", new ModeSwitchboard()), State("Reward", new BeginConversation(), new DialogueBox()),
                State("Gift and End", new SpawnPickup { mode = SpawnPickup.Mode.DaveStyleFloorReward,
                    spawnLocation = SpawnPickup.SpawnLocation.GiveToPlayer },
                    new GiveConsumable { amount = 15f }, Mode("modeComplete"), new EndConversation(),
                    new ChangeSaveStat { stat = TrackedStats.GUNSLING_KING_CHALLENGES_COMPLETED, statChange = 1f }) });
            plugin.fixtureServant.Fsm.transitions.Add("modeQuest", "Reward");
            Array.Find(plugin.fixtureKing.Fsm.States, state => state.Name == "Accepted").finishedTarget = "Begin Quest";
            Array.Find(plugin.fixtureServant.Fsm.States, state => state.Name == "Reward").finishedTarget = "Gift and End";
            Array.Find(plugin.fixtureServant.Fsm.States, state => state.Name == "Gift and End").sequence = true;
            return plugin;
        }

        private CheckGunslingChallengeComplete Checker()
        { return NpcGunslingAction<CheckGunslingChallengeComplete>(fixtureKing); }

        private void Pay(GunslingChallengeType challenge, bool begin)
        {
            CheckTargetRoomComplete roomCheck = NpcGunslingAction<CheckTargetRoomComplete>(fixtureKing);
            bool available = (bool)AccessTools.Method(typeof(CheckTargetRoomComplete), "CheckRoom").Invoke(roomCheck, new object[] { true });
            Check(available && fixtureSource.injectionTarget == fixtureTarget, "native CheckRoom selects actual fallback");
            fixtureKing.FsmVariables.GetFsmInt("ChallengeType").Value = (int)challenge;
            fixtureKing.GetComponent<TalkDoerLite>().TalkingPlayer = GameManager.Instance.PrimaryPlayer;
            if (challenge == GunslingChallengeType.SPECIFIC_GUN)
            {
                NpcGunslingAction<SelectGunslingGun>(fixtureKing).SelectedObject = PickupObjectDatabase.GetById(31).gameObject;
                fixtureKing.Fsm.SetState("Give Gun");
            }
            fixtureKing.Fsm.SetState("Accepted");
            if (begin) fixtureKing.Fsm.AdvanceDialogue();
        }

        private byte[] Snapshot()
        { PersistClientRecovery(); return saved; }

        private static EtgMultiplayerPlugin Restart(byte[] bytes)
        {
            EtgMultiplayerPlugin restored = Fresh();
            ClientRecoveryJournal journal = DecodeClientJournal(bytes);
            Check(journal != null, "real journal decoder accepts snapshot");
            Check(restored.NpcGunslingRecoveryReady(journal), "new scene has enabled FSMs and target room state");
            restored.RestoreClientJournalTransaction(journal);
            return restored;
        }

        private void Claim(PlayerController player)
        {
            fixtureServant.GetComponent<TalkDoerLite>().TalkingPlayer = player;
            fixtureServant.Fsm.SetState("Mode Switchboard");
            Check(fixtureServant.Fsm.ActiveState.Name == "Reward", "native servant switchboard offers unclaimed reward");
            fixtureServant.Fsm.AdvanceDialogue();
        }

        private static void PaidDialogue()
        {
            EtgMultiplayerPlugin original = Fresh();
            original.Pay(GunslingChallengeType.SPECIFIC_GUN, false);
            Check(original.saved != null && original.fixtureKing.Fsm.ActiveState.Name == "Accepted"
                && original.fixtureKing.FsmVariables.GetFsmString("currentMode").Value == "modeBegin",
                "payment saves while nonsequence acceptance dialogue is unfinished");
            Gun oldGun = GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Single();
            EtgMultiplayerPlugin restored = Restart(original.saved);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(player.carriedConsumables.Currency == 85 && player.inventory.AllGuns.Count == 1,
                "debited wallet and actual supplied inventory survive together");
            Check(restored.Checker().GunToUse == player.inventory.AllGuns[0] && restored.Checker().GunToUse != oldGun,
                "checker binds the fresh inventory instance");
            restored.fixtureKing.GetComponent<TalkDoerLite>().TalkingPlayer = player;
            int grants = FixtureCounters.gunGrants;
            restored.fixtureKing.Fsm.SetState("Mode Switchboard");
            Check(restored.fixtureKing.Fsm.ActiveState.Name == "Accepted" && FixtureCounters.dialogues == 1
                && player.carriedConsumables.Currency == 85 && FixtureCounters.gunGrants == grants,
                "next interaction resumes acceptance without another debit or gun");
            restored.fixtureKing.Fsm.AdvanceDialogue();
            Check(restored.Checker().ChallengeRoom == restored.fixtureTarget
                && restored.fixtureSource.injectionTarget == restored.fixtureTarget,
                "native OnEnter reads saved fallback from injectionTarget");
        }

        private static void ActiveTasks()
        {
            foreach (GunslingChallengeType challenge in Enum.GetValues(typeof(GunslingChallengeType)))
            {
                EtgMultiplayerPlugin original = Fresh();
                original.Pay(challenge, true);
                EtgMultiplayerPlugin restored = Restart(original.Snapshot());
                Check(restored.Checker().ChallengeType == challenge && restored.Checker().ChallengeRoom == restored.fixtureTarget,
                    challenge + " resumes native checker and actual target");
                if (challenge == GunslingChallengeType.DAISUKE_CHALLENGES)
                    Check(ChallengeManager.Instance.GunslingTargetRoom == restored.fixtureTarget,
                        "temporary native entry binds target without a second payment");
                restored.fixtureTarget.enemies = false;
                restored.Checker().OnLateUpdate();
                Check(restored.npcGunslingTasks[0].phase == NpcGunslingPhase.Succeeded
                    && restored.fixtureServant.FsmVariables.GetFsmString("currentMode").Value == "modeQuest",
                    challenge + " native clear enables later servant reward");
                if (challenge == GunslingChallengeType.SPECIFIC_GUN)
                    Check(GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Count == 0, "success removes restored supplied gun");
            }
        }

        private static void Failures()
        {
            foreach (GunslingChallengeType challenge in new[] { GunslingChallengeType.NO_DAMAGE,
                GunslingChallengeType.NO_DODGE_ROLL, GunslingChallengeType.SPECIFIC_GUN })
            {
                EtgMultiplayerPlugin original = Fresh(); original.Pay(challenge, true);
                EtgMultiplayerPlugin restored = Restart(original.Snapshot());
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (challenge == GunslingChallengeType.NO_DAMAGE) player.healthHaver.Damage();
                else if (challenge == GunslingChallengeType.NO_DODGE_ROLL) { player.IsDodgeRolling = true; restored.Checker().OnUpdate(); }
                else
                {
                    Gun wrong = player.inventory.AddGunToInventory((Gun)PickupObjectDatabase.GetById(40), false);
                    player.Fire(wrong, false);
                }
                Check(restored.npcGunslingTasks[0].phase == NpcGunslingPhase.Failed, challenge + " failure uses native condition");
                float failuresBefore = GameStatsManager.Instance.Stat(TrackedStats.GUNSLING_KING_CHALLENGES_FAILED);
                EtgMultiplayerPlugin terminal = Restart(restored.Snapshot());
                Check(terminal.fixtureKing.Fsm.ActiveState.Name == "Idle"
                    && terminal.fixtureKing.FsmVariables.GetFsmString("currentMode").Value == "modeFail"
                    && GameStatsManager.Instance.Stat(TrackedStats.GUNSLING_KING_CHALLENGES_FAILED) == failuresBefore,
                    "failed restore does not replay failure stats or checker");
                if (challenge == GunslingChallengeType.SPECIFIC_GUN)
                    Check(GameManager.Instance.PrimaryPlayer.inventory.AllGuns.All(gun => !gun.IsMinusOneGun),
                        "failed inventory does not resurrect supplied gun");
            }
        }

        private static void GunBeamAndFullInventory()
        {
            EtgMultiplayerPlugin original = Fresh(); original.Pay(GunslingChallengeType.SPECIFIC_GUN, true);
            EtgMultiplayerPlugin restored = Restart(original.Snapshot());
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.Fire(player.inventory.AllGuns[0], true);
            Check(restored.npcGunslingTasks[0].phase == NpcGunslingPhase.Active, "correct beam uses restored selected prefab");
            player.Fire(player.inventory.AddGunToInventory((Gun)PickupObjectDatabase.GetById(40), false), true);
            Check(restored.npcGunslingTasks[0].phase == NpcGunslingPhase.Failed, "wrong beam fails after new process");
            original = Fresh();
            GameManager.Instance.PrimaryPlayer.inventory.maxGuns = 0;
            original.Pay(GunslingChallengeType.SPECIFIC_GUN, true);
            Check(original.Checker().GunToUse == null && GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Count == 0,
                "real native full-inventory grant returns null");
            restored = Restart(original.Snapshot());
            Check(restored.Checker().GunToUse == null && restored.Checker().GunToUsePrefab == null
                && GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Count == 0,
                "paid full-inventory task never synthesizes a supplied gun or cleanup binding");
            Check(NpcGunslingAction<SelectGunslingGun>(restored.fixtureKing).SelectedObject == PickupObjectDatabase.GetById(31).gameObject,
                "selected challenge prefab survives even without a granted instance");
        }

        private static EtgMultiplayerPlugin Won()
        {
            EtgMultiplayerPlugin original = Fresh(); original.Pay(GunslingChallengeType.NO_DAMAGE, true);
            original.fixtureTarget.enemies = false; original.Checker().OnLateUpdate();
            original.fixtureKing.Fsm.SetState("Inform Reward and Complete 2");
            return original;
        }

        private static void Rewards()
        {
            EtgMultiplayerPlugin original = Won();
            EtgMultiplayerPlugin restored = Restart(original.Snapshot());
            Check(restored.fixtureKing.FsmVariables.GetFsmString("currentMode").Value == "modeComplete"
                && restored.fixtureServant.FsmVariables.GetFsmString("currentMode").Value == "modeQuest",
                "King complete remains independent of servant awaiting claim");
            restored.Claim(GameManager.Instance.PrimaryPlayer);
            Check(FixtureCounters.rewardRolls == 1 && FixtureCounters.itemGrants == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 100, "native item and refund execute once");
            float completed = GameStatsManager.Instance.Stat(TrackedStats.GUNSLING_KING_CHALLENGES_COMPLETED);
            restored = Restart(restored.Snapshot());
            Check(restored.fixtureServant.FsmVariables.GetFsmString("currentMode").Value == "modeComplete"
                && GameManager.Instance.PrimaryPlayer.items.Count == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 100
                && FixtureCounters.rewardRolls == 0 && GameStatsManager.Instance.Stat(TrackedStats.GUNSLING_KING_CHALLENGES_COMPLETED) == completed,
                "claimed restore preserves inventory and money without reward/stat replay");
            original = Won();
            PlayerController payer = GameManager.Instance.PrimaryPlayer, later = Player("later talking player");
            GameManager.Instance.PrimaryPlayer = later;
            GameManager.Instance.AllPlayers = new[] { later };
            later.carriedConsumables.Currency = 7;
            original.Claim(later);
            Check(later.items.Count == 1 && later.carriedConsumables.Currency == 22 && payer.items.Count == 0
                && payer.carriedConsumables.Currency == 85, "native reward retains later TalkingPlayer instead of payer");
        }

        private static void PartialAndGroundRewards()
        {
            EtgMultiplayerPlugin original = Won();
            original.fixtureServant.Fsm.pauseAfterAction = typeof(SpawnPickup);
            original.Claim(GameManager.Instance.PrimaryPlayer);
            Check(original.npcGunslingTasks[0].rewardSteps == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 85,
                "process cut after actual item action leaves refund and stat pending");
            EtgMultiplayerPlugin restored = Restart(original.saved);
            restored.Claim(GameManager.Instance.PrimaryPlayer);
            Check(FixtureCounters.rewardRolls == 0 && GameManager.Instance.PrimaryPlayer.items.Count == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 100,
                "item-complete snapshot continues currency and stats without reroll");
            original = Won();
            original.fixtureServant.Fsm.pauseAfterAction = typeof(GiveConsumable);
            original.Claim(GameManager.Instance.PrimaryPlayer);
            Check(original.npcGunslingTasks[0].rewardSteps == 3, "actual sequence refund boundary leaves only stat pending");
            float beforeStat = GameStatsManager.Instance.Stat(TrackedStats.GUNSLING_KING_CHALLENGES_COMPLETED);
            restored = Restart(original.saved);
            restored.Claim(GameManager.Instance.PrimaryPlayer);
            Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 100 && FixtureCounters.rewardRolls == 0
                && GameStatsManager.Instance.Stat(TrackedStats.GUNSLING_KING_CHALLENGES_COMPLETED) == beforeStat + 1,
                "refund-complete sequence resumes only unfinished stat");
            original = Won(); GameManager.Instance.PrimaryPlayer.maxActiveItemsHeld = 0;
            original.Claim(GameManager.Instance.PrimaryPlayer);
            Check(original.npcGunslingTasks[0].ground != null && IsNpcPersonalReward(original.npcGunslingTasks[0].ground),
                "native full active inventory records exact personal ground result");
            restored = Restart(original.Snapshot());
            Check(restored.npcGunslingTasks[0].ground != null && FixtureCounters.rewardRolls == 0
                && restored.npcGunslingTasks[0].ground.PickupObjectId == 600,
                "uncollected actual ground reward restores without reroll");
            restored.npcGunslingTasks[0].ground.Pickup(GameManager.Instance.PrimaryPlayer);
            restored = Restart(restored.Snapshot());
            Check(restored.npcGunslingTasks[0].ground == null && GameManager.Instance.PrimaryPlayer.items.Count == 1,
                "collected reward does not recreate ground copy");
            original = Won(); GameStatsManager.Instance.IsRainbowRun = true;
            original.Claim(GameManager.Instance.PrimaryPlayer);
            Check(FixtureCounters.notes == 1 && GameManager.Instance.PrimaryPlayer.items.Count == 0,
                "rainbow reward follows native note branch");
            restored = Restart(original.Snapshot());
            Check(FixtureCounters.notes == 0 && FixtureCounters.rewardRolls == 0 && restored.npcGunslingTasks[0].rewardSteps == 7,
                "completed rainbow reward is not replayed");
            GameStatsManager.Instance.IsRainbowRun = false;
        }

        private static void ReadinessAndLegacy()
        {
            EtgMultiplayerPlugin original = Fresh(); original.Pay(GunslingChallengeType.NO_DAMAGE, true);
            byte[] bytes = original.Snapshot();
            EtgMultiplayerPlugin restored = Fresh(); ClientRecoveryJournal journal = DecodeClientJournal(bytes);
            restored.fixtureKing.enabled = false;
            Check(restored.NpcGunslingRecoveryReady(journal), "disabled Dungeon FSM does not block recovery completion");
            restored.fixtureKing.enabled = true; restored.networkRooms.Clear();
            Check(!restored.NpcGunslingRecoveryReady(journal), "waits for actual target room authority");
            restored.networkRooms.Add(30, new object()); restored.RestoreClientJournalTransaction(journal);
            NpcGunslingTask first = restored.npcGunslingTasks[0];
            restored.RestoreClientJournalTransaction(journal);
            Check(restored.npcGunslingTasks.Count == 1 && ReferenceEquals(first, restored.npcGunslingTasks[0]),
                "same recovery transaction does not reinstall task");
            restored = Fresh(); restored.myFloor = 5; restored.RestoreClientJournalTransaction(journal);
            Check(restored.npcGunslingTasks.Count == 0, "old floor task does not bind new floor NPC");
            original = Fresh(); original.Pay(GunslingChallengeType.SPECIFIC_GUN, true);
            journal = original.CaptureClientJournal();
            ClientRecoveryJournal current = DecodeClientJournal(EncodeClientJournal(journal));
            journal.gunslingTasks.Clear();
            restored = Restart(EncodeLegacy12(journal));
            Check(restored.npcGunslingTasks.Count == 0 && GameManager.Instance.PrimaryPlayer.inventory.AllGuns[0].IsMinusOneGun,
                "actual legacy12 writer does not invent paid task from MinusOne or permanent flags");
            restored = Restart(EncodeLegacy13(journal));
            Check(restored.npcGunslingTasks.Count == 0, "actual legacy13 writer retains unknown task");
            current.jail = new NpcJailRecovery { held = 1 };
            current.jail.unlocked.Add(42);
            ClientRecoveryJournal combined = DecodeClientJournal(EncodeClientJournal(current));
            Check(combined != null && combined.jail.held == 1 && combined.jail.unlocked.Single() == 42
                && combined.gunslingTasks.Single().phase == NpcGunslingPhase.Active,
                "real jail section precedes task without consuming task bytes");
        }

        private static void PaidExitAndCompletedTarget()
        {
            EtgMultiplayerPlugin original = Fresh(); original.Pay(GunslingChallengeType.NO_DAMAGE, false);
            original.fixtureKing.Fsm.SetState("Idle");
            original.fixtureKing.GetComponent<TalkDoerLite>().TalkingPlayer = GameManager.Instance.PrimaryPlayer;
            original.fixtureKing.Fsm.SetState("Mode Switchboard");
            Check(original.fixtureKing.Fsm.ActiveState.Name == "Accepted"
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 85,
                "paid dialogue exit resumes without new payment in the same process");
            original.fixtureKing.Fsm.AdvanceDialogue();
            byte[] snapshot = original.saved;
            EtgMultiplayerPlugin restored = Fresh(); restored.fixtureTarget.enemies = false;
            restored.RestoreClientJournalTransaction(DecodeClientJournal(snapshot));
            restored.Checker().OnLateUpdate();
            Check(restored.npcGunslingTasks[0].phase == NpcGunslingPhase.Succeeded,
                "authoritative target cleared while absent completes through native checker");
        }

        private static void InactiveRoomRecovery()
        {
            foreach (bool active in new[] { false, true })
            {
                EtgMultiplayerPlugin original = Fresh(); original.Pay(GunslingChallengeType.SPECIFIC_GUN, active);
                byte[] bytes = original.Snapshot();
                EtgMultiplayerPlugin restored = Fresh();
                foreach (PlayMakerFSM machine in new[] { restored.fixtureKing, restored.fixtureServant })
                {
                    machine.gameObject.activeInHierarchy = false;
                    machine.enabled = false;
                    machine.Fsm.Started = machine.Fsm.Active = false;
                }
                ClientRecoveryJournal journal = DecodeClientJournal(bytes);
                Check(restored.NpcGunslingRecoveryReady(journal), "inactive distant NPC room permits inventory transaction and handshake");
                restored.RestoreClientJournalTransaction(journal);
                NpcGunslingTask task = restored.npcGunslingTasks.Single();
                Check(!task.kingInstalled && !task.servantInstalled && restored.clientJournalRestores[GameManager.Instance.PrimaryPlayer].completed,
                    "inactive task is committed while native FSM installation is deferred");
                byte[] pending = restored.Snapshot();
                Check(DecodeClientJournal(pending).gunslingTasks.Single().gunIndex == 0,
                    "snapshot before NPC activation retains actual supplied gun binding");
                restored.fixtureKing.gameObject.activeInHierarchy = true;
                restored.fixtureKing.enabled = true;
                restored.fixtureKing.OnEnable();
                Check(!task.kingInstalled, "first OnEnable does not install before native Start");
                restored.fixtureKing.Start();
                Check(task.kingInstalled && task.king.Fsm.ActiveState.Name == (active ? "Wait For Quest Complete" : "Idle")
                    && restored.Checker().GunToUse == GameManager.Instance.PrimaryPlayer.inventory.AllGuns[0],
                    "native Start installs saved phase and fresh inventory gun exactly once");
                if (active)
                {
                    restored.fixtureTarget.enemies = false;
                    restored.Checker().OnLateUpdate();
                }
                restored.fixtureServant.gameObject.activeInHierarchy = true;
                restored.fixtureServant.enabled = true;
                restored.fixtureServant.OnEnable(); restored.fixtureServant.Start();
                Check(task.servantInstalled && restored.fixtureServant.FsmVariables.GetFsmString("currentMode").Value
                    == (active ? "modeQuest" : "modeBegin"), "later servant activation installs current reward eligibility");
                if (active)
                {
                    restored.Claim(GameManager.Instance.PrimaryPlayer);
                    restored.fixtureServant.OnEnable();
                    Check(restored.fixtureServant.FsmVariables.GetFsmString("currentMode").Value == "modeComplete",
                        "subsequent OnEnable does not roll back claimed state");
                }
            }
        }

        private static void JournalSchema()
        {
            EtgMultiplayerPlugin original = Fresh(); original.Pay(GunslingChallengeType.SPECIFIC_GUN, true);
            ClientRecoveryJournal journal = original.CaptureClientJournal();
            journal.jail = new NpcJailRecovery { held = 1 };
            journal.jail.unlocked.Add(42);
            journal.jail.flags.Add(GungeonFlags.GUNSLING_KING_RESCUED_FROM_CELL);
            journal.jail.npcs.Add(new NpcJailFsmRecovery { position = new Vector2(10, 0), fsm = "Jail FSM",
                mode = "modeComplete", talked = true, hasTalked = true });
            byte[] old12File = PackLegacy12(2, EncodeLegacy12(journal));
            byte[] old13File = PackLegacy13(2, EncodeLegacy13(journal));
            byte[] new14File = PackRecoveryFile(2, EncodeClientJournal(journal));
            Check(BitConverter.ToUInt16(old12File, 4) == 12 && BitConverter.ToUInt16(old13File, 4) == 13
                && BitConverter.ToUInt16(new14File, 4) == 14, "actual old12/old13/new14 file writers retain their versions");
            ClientRecoveryJournal old12 = DecodeClientJournal(UnpackRecoveryFile(2, old12File));
            ClientRecoveryJournal old13 = DecodeClientJournal(UnpackRecoveryFile(2, old13File));
            ClientRecoveryJournal current = DecodeClientJournal(UnpackRecoveryFile(2, new14File));
            Check(old12 != null && old12.jail == null && old12.gunslingTasks.Count == 0,
                "actual old12 without either tail stays unknown");
            Check(old13 != null && old13.jail != null && old13.jail.held == 1
                && old13.jail.unlocked.Single() == 42 && old13.jail.npcs.Single().talked && old13.gunslingTasks.Count == 0,
                "actual old13 preserves jail while absent task stays unknown");
            Check(current != null && current.jail != null && current.jail.npcs.Single().hasTalked
                && current.jail.flags.Single() == GungeonFlags.GUNSLING_KING_RESCUED_FROM_CELL
                && current.gunslingTasks.Count == 1 && current.gunslingTasks[0].phase == NpcGunslingPhase.Active
                && current.gunslingTasks[0].gunIndex == 0 && current.gunslingTasks[0].target == 30,
                "new14 file roundtrip preserves jail then actual task and supplied instance binding");
            foreach (ClientRecoveryJournal decoded in new[] { old12, old13, current })
            {
                Check(decoded != null && decoded.npcTransactions.Length >= 4,
                    "decoded journal contains legal nonzero nested trade payload");
                if (decoded == null) continue;
                Check(NpcTradeCodec.Decode(decoded.npcTransactions).Count == 0, "real nested trade decoder accepts empty ledger");
                NpcTradeCodec.ValidateOwner(decoded.npcTransactions, decoded.identity, decoded.epoch, decoded.floor);
            }
            journal.gunslingTasks.Clear();
            ClientRecoveryJournal empty14 = DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, EncodeClientJournal(journal))));
            Check(empty14 != null && empty14.jail.held == 1 && empty14.gunslingTasks.Count == 0,
                "new14 without task remains unknown despite MinusOne and jail flags");
            byte[] host = PackRecoveryFile(1, new byte[] { 1 });
            Check(HostCheckpointFormat == 14 && BitConverter.ToUInt16(host, 4) == 14
                && UnpackRecoveryFile(1, host) != null, "HCP14 framing remains unchanged");
            foreach (ushort version in new ushort[] { 12, 13 })
            {
                byte[] alteredHost = (byte[])host.Clone();
                BitConverter.GetBytes(version).CopyTo(alteredHost, 4);
                Check(UnpackRecoveryFile(1, alteredHost) == null, "legacy client exception does not admit host format " + version);
            }
            foreach (ushort version in new ushort[] { 11, 15 })
            {
                byte[] unsupported = (byte[])new14File.Clone();
                BitConverter.GetBytes(version).CopyTo(unsupported, 4);
                Check(UnpackRecoveryFile(2, unsupported) == null, "unsupported client version " + version + " stays rejected");
            }
        }

        public static int Main(string[] arguments)
        {
            string selected = arguments.Length == 0 ? "all" : arguments[0];
            GameStatsManager.Instance = new GameStatsManager();
            Harmony harmony = new Harmony("etgm.fixture.gunsling.task");
            new EtgMultiplayerPlugin().InstallNpcGunslingTaskHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(SpawnPickup), "OnEnter"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcPersonalRewardSiteTranspiler"));
            if (selected == "all" || selected == "schema") Run("journal-schema-12-13-14", JournalSchema);
            if (selected == "all" || selected == "paid") Run("paid-dialogue", PaidDialogue);
            if (selected == "all" || selected == "active")
            {
                Run("four-active-tasks", ActiveTasks);
                Run("native-failure-and-terminal", Failures);
                Run("beam-and-full-gun-inventory", GunBeamAndFullInventory);
            }
            if (selected == "all" || selected == "rewards")
            {
                Run("reward-and-later-talker", Rewards);
                Run("partial-and-ground-reward", PartialAndGroundRewards);
            }
            if (selected == "all") Run("readiness-replay-floor-legacy", ReadinessAndLegacy);
            if (selected == "all" || selected == "paid") Run("paid-exit-and-cleared-target", PaidExitAndCompletedTarget);
            if (selected == "all" || selected == "inactive") Run("inactive-room-first-activation", InactiveRoomRecovery);
            if (cases == 0) { errors++; Console.WriteLine("ERROR unknown case: " + selected); }
            Console.WriteLine("NPC-GUNSLING-TASK cases=" + cases + " checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
