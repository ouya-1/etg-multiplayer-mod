using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
        private static int NPCWinchesterShotIndex;
        private FixtureWorld fixture;

        private static void Check(bool condition, string detail)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + currentCase + ": " + detail);
        }

        private static void Need(bool condition, string detail)
        {
            Check(condition, detail);
            if (!condition) throw new FixtureAssertion();
        }

        private sealed class FixtureAssertion : Exception { }

        private static void Run(string name, Action action)
        {
            cases++; currentCase = name;
            try { action(); }
            catch (FixtureAssertion) { }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + ": " + error); }
        }

        private sealed class FixtureSave
        {
            public byte[] section;
            public int currency, bounces, gunCount;
            public float additionalBounces;
            public RecoveryInventory inventory = new RecoveryInventory();
            public GameStatsManager stats;
            public string[] events;
        }

        private sealed class FixtureWorld
        {
            public RoomHandler room;
            public ArtfulDodgerRoomController controller;
            public PlayMakerFSM machine;
            public TalkDoerLite npc;
            public ArtfulDodgerCameraManipulator camera;
            public PlayerController player;
            public ArtfulDodgerTargetController[] targets = new ArtfulDodgerTargetController[4];
            public Gun Gun { get { return player.CurrentGun; } }
        }

        private void Reset(int bounces = 2, bool reverse = false, bool keepStats = false)
        {
            Fixture.Reset();
            npcWinchesterGames.Clear(); npcGunslingTasks.Clear();
            NPCWinchesterShotIndex = 0;
            lastSave = null; persistCalls = 0;
            Instance = this;
            ClientRecoveryBlocked = false; sessionStarted = true;
            if (!keepStats) GameStatsManager.Instance = new GameStatsManager();
            fixture = new FixtureWorld();
            GameManager manager = new GameManager();
            GameManager.Instance = manager;
            fixture.room = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(100, 100) } };
            manager.Dungeon.data.rooms.Add(fixture.room);
            fixture.player = new GameObject("player").AddComponent<PlayerController>();
            fixture.player.gameObject.AddComponent<SpeculativeRigidbody>();
            manager.PrimaryPlayer = manager.BestActivePlayer = fixture.player;
            manager.AllPlayers = new[] { fixture.player };
            fixture.player.CenterPosition = new Vector2(100, 100);
            fixture.player.transform.position = new Vector3(100, 100);
            fixture.player.CurrentRoom = fixture.room;
            fixture.player.carriedConsumables.Currency = 100;
            fixture.controller = new GameObject("room").AddComponent<ArtfulDodgerRoomController>();
            fixture.controller.NumberShots = 4f;
            fixture.controller.NumberBounces = bounces;
            fixture.controller.FixtureRoom = fixture.room;
            fixture.controller.transform.position = new Vector3(100, 100);
            fixture.room.members.Add(fixture.controller);
            fixture.npc = new GameObject("NPC_Artful_Dodger").AddComponent<TalkDoerLite>();
            fixture.npc.room = fixture.room;
            fixture.npc.TalkingPlayer = fixture.player;
            fixture.npc.gameObject.AddComponent<Renderer>();
            fixture.npc.gameObject.AddComponent<SpeculativeRigidbody>();
            PathMover npcPath = fixture.npc.gameObject.AddComponent<PathMover>();
            npcPath.Path = new SerializedPath();
            npcPath.Path.nodes.Add(new Vector2(103, 108));
            fixture.machine = BuildMachine(fixture.npc);
            fixture.room.members.Add(fixture.machine);
            int[] order = reverse ? new[] { 3, 1, 0, 2 } : new[] { 2, 0, 3, 1 };
            foreach (int identity in order)
            {
                GameObject root = new GameObject("target-" + identity);
                root.transform.position = new Vector3(110 + identity * 3, 105);
                root.AddComponent<Renderer>(); tk2dSprite sprite = root.AddComponent<tk2dSprite>();
                SpeculativeRigidbody body = root.AddComponent<SpeculativeRigidbody>();
                PathMover path = root.AddComponent<PathMover>();
                path.Path = new SerializedPath(); path.Paused = true;
                ArtfulDodgerTargetController target = root.AddComponent<ArtfulDodgerTargetController>();
                target.PlacedPosition = new IntVector2(110 + identity * 3, 105);
                target.FixtureRoom = fixture.room; target.specRigidbody = body; target.sprite = sprite;
                target.ShadowRenderer = new GameObject("shadow").AddComponent<Renderer>();
                target.Sparkles = new GameObject("sparkles"); target.Sparkles.SetActive(false);
                fixture.room.members.Add(target); fixture.targets[identity] = target;
                Fixture.PendingStarts.Remove(target);
                target.FixtureStart();
            }
            fixture.camera = new GameObject("camera-zone").AddComponent<ArtfulDodgerCameraManipulator>();
            fixture.camera.ConfigureOnPlacement(fixture.room); fixture.room.members.Add(fixture.camera);
            GameObject gunPrefab = new GameObject("ArtfulDodger");
            gunPrefab.scene = new UnityEngine.SceneManagement.Scene();
            Gun template = gunPrefab.AddComponent<Gun>(); template.PickupObjectId = 251;
            GameObject shotPrefabRoot = new GameObject("ArtfulDodgerProjectile");
            shotPrefabRoot.scene = new UnityEngine.SceneManagement.Scene();
            Projectile shotPrefab = shotPrefabRoot.AddComponent<Projectile>();
            shotPrefab.baseData.range = 10f; shotPrefab.baseData.speed = 10f;
            shotPrefabRoot.AddComponent<BounceProjModifier>();
            shotPrefabRoot.AddComponent<ArtfulDodgerProjectileController>();
            shotPrefabRoot.AddComponent<SpeculativeRigidbody>();
            template.DefaultModule = new ProjectileModule { projectile = shotPrefab };
            template.DefaultModule.projectiles.Add(shotPrefab);
            PickupObjectDatabase.Items.Add(251, template);
            Fixture.StartPending();
            Fixture.Frame();
        }

        private static PlayMakerFSM BuildMachine(TalkDoerLite npc)
        {
            PlayMakerFSM machine = npc.gameObject.AddComponent<PlayMakerFSM>();
            Fsm fsm = machine.Fsm = new Fsm { Name = "DODGER Game of Skill FSM", FsmComponent = machine };
            string[] names = { "Idle", "Switchboard", "Pay", "Paid Pause", "Give Gun & Start", "Game Ongoing",
                "Successfully Hit Target", "End Conversation Final", "Outro" };
            fsm.States = names.Select(name => new FsmState { Name = name, Fsm = fsm, Owner = npc.gameObject,
                Actions = new FsmStateAction[0] }).ToArray();
            Func<string, FsmState> state = name => fsm.States.First(value => value.Name == name);
            state("Pay").Actions = new FsmStateAction[] { new TakeConsumable {
                consumableType = BravePlayMakerUtility.ConsumableType.Currency, amount = 30f,
                success = new FsmEvent("paid"), failure = new FsmEvent("poor") } };
            state("Pay").Transitions.Add("paid", "Paid Pause"); state("Pay").Transitions.Add("poor", "Idle");
            state("Switchboard").Actions = new FsmStateAction[] { new ModeSwitchboard() };
            state("Outro").Actions = new FsmStateAction[] { new Teleport() };
            state("Give Gun & Start").Actions = new FsmStateAction[] {
                new SpawnArtfulDodgerGun { mode = SpawnArtfulDodgerGun.Mode.SpecifyPickup, pickupId = 251 },
                new SetMode { mode = new FsmString { Value = "modeGame" }, jumpToMode = new FsmBool() },
                new FixtureAction { Run = action => action.Fsm.SetState("Game Ongoing") } };
            state("Game Ongoing").Transitions.Add("ArtfulDodgerSuccess", "Successfully Hit Target");
            state("Game Ongoing").Transitions.Add("ArtfulDodgerFailure", "Successfully Hit Target");
            state("Successfully Hit Target").Transitions.Add("dialogue-finished", "End Conversation Final");
            state("End Conversation Final").Actions = new FsmStateAction[] {
                new FixtureAction { Run = action => action.Fsm.Variables.GetFsmBool("ShouldSpawnChest").Value = true },
                new SetMode { mode = new FsmString { Value = "modeComplete" }, jumpToMode = new FsmBool() } };
            fsm.GlobalTransitions.Add("modeBegin", "Idle"); fsm.GlobalTransitions.Add("modeGame", "Game Ongoing");
            fsm.GlobalTransitions.Add("modeComplete", "Outro");
            fsm.Variables.GetFsmString("currentMode").Value = "modeBegin";
            foreach (string name in new[] { "VictoryTextKey", "VictoryTextKey2", "VictoryAnim" })
                fsm.Variables.GetFsmString(name).Value = "";
            fsm.Variables.GetFsmBool("SilentEnd"); fsm.Variables.GetFsmBool("ShouldSpawnChest");
            fsm.Init(machine);
            return machine;
        }

        private FixtureSave SaveFixture()
        {
            FixtureSave saved = new FixtureSave {
                currency = fixture.player.carriedConsumables.Currency, bounces = (int)fixture.controller.NumberBounces,
                additionalBounces = fixture.player.stats.AdditionalBounces,
                gunCount = fixture.player.inventory.AllGuns.Count,
                stats = new GameStatsManager(), events = Fixture.RewardEvents.ToArray() };
            foreach (Gun gun in fixture.player.inventory.AllGuns)
                saved.inventory.guns.Add(new RecoveryEquipment { state = new PickupState { pickupId = gun.PickupObjectId } });
            foreach (var entry in GameStatsManager.Instance.Stats) saved.stats.Stats.Add(entry.Key, entry.Value);
            foreach (var entry in GameStatsManager.Instance.Flags) saved.stats.Flags.Add(entry.Key, entry.Value);
            saved.stats.FlagWrites = GameStatsManager.Instance.FlagWrites;
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                WriteNpcWinchesterGames(writer, CaptureNpcWinchesterGames(fixture.player));
                saved.section = stream.ToArray();
            }
            return saved;
        }

        private ClientRecoveryJournal ReadFixture(FixtureSave saved)
        {
            using (BinaryReader reader = new BinaryReader(new MemoryStream(saved.section)))
            {
                ClientRecoveryJournal journal = new ClientRecoveryJournal { floor = 1,
                    npcWinchesterGames = ReadNpcWinchesterGames(reader, saved.inventory) };
                if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Unread section bytes");
                return journal;
            }
        }

        private void RestoreFixture(FixtureSave saved, bool startBeforeWarp = false)
        {
            Reset(saved.bounces, true, true);
            GameStatsManager.Instance = saved.stats; Fixture.RewardEvents.AddRange(saved.events);
            fixture.player.carriedConsumables.Currency = saved.currency;
            fixture.player.stats.AdditionalBounces = saved.additionalBounces;
            for (int index = 0; index < saved.gunCount; index++) Fixture.GiveGun(fixture.player).CurrentAmmo = 99;
            ClientRecoveryJournal journal = ReadFixture(saved);
            Need(NpcWinchesterRecoveryReady(journal), "restore-ready-four-native-started-targets");
            ClientRecoveryBlocked = true;
            if (startBeforeWarp && fixture.Gun != null)
            {
                fixture.Gun.transform.position = new Vector3(999, 999);
                Fixture.StartPending();
                Check(npcWinchesterGames.Count == 0 && persistCalls == 0, "blocked-gun-start-before-warp-does-not-record");
                fixture.Gun.transform.position = fixture.player.transform.position;
            }
            RestoreNpcWinchesterGames(new ClientJournalRestore { snapshot = journal, player = fixture.player, floor = 1 });
            Fixture.StartPending();
            Check(!npcWinchesterGames[0].machineInstalled, "blocked-restore-defers-machine-install");
            ClientRecoveryBlocked = false;
            Fixture.Frame(0f);
            Check(npcWinchesterGames[0].machineInstalled, "unblocked-restore-installs-machine");
        }

        private void RestoreInPlace(FixtureSave saved)
        {
            ClientRecoveryJournal journal = ReadFixture(saved);
            Need(NpcWinchesterRecoveryReady(journal), "restore-ready-four-native-started-targets");
            ClientRecoveryBlocked = true;
            RestoreNpcWinchesterGames(new ClientJournalRestore { snapshot = journal, player = fixture.player, floor = 1 });
            Fixture.StartPending();
            ClientRecoveryBlocked = false;
            Fixture.Frame(0f);
            Check(npcWinchesterGames[0].machineInstalled, "unblocked-restore-installs-machine");
        }

        private void Pay() { fixture.machine.Fsm.SetState("Pay"); }

        private void BeginGame()
        {
            Pay(); Need(npcWinchesterGames.Count == 1, "payment-real-transpiler-created-record");
            fixture.machine.Fsm.SetState("Give Gun & Start"); Fixture.StartPending();
            Need(fixture.Gun != null && fixture.Gun.GetComponent<ArtfulDodgerGunController>() != null,
                "native-spawn-delivered-actual-gun");
            Check(fixture.targets.All(target => target.specRigidbody.enabled && !target.sprite.renderer.enabled),
                "activation-synchronous-first-yield");
            Fixture.Frames(16);
            Check(fixture.targets.All(target => target.sprite.renderer.enabled && !target.GetComponent<PathMover>().Paused),
                "activation-wait-completes-and-unpauses");
        }

        private Projectile Fire(ArtfulDodgerTargetController target = null)
        {
            Gun gun = fixture.Gun; Need(gun != null && gun.CurrentAmmo > 0, "fire-has-actual-ammo");
            GameObject root = new GameObject("ArtfulDodgerProjectile");
            Projectile projectile = root.AddComponent<Projectile>();
            projectile.PossibleSourceGun = gun; projectile.Owner = fixture.player;
            projectile.transform.position = new Vector3(120 + NPCWinchesterShotIndex, 110, -1f);
            NPCWinchesterShotIndex++;
            projectile.Direction = new Vector2(1, 0); projectile.Speed = 12f;
            projectile.baseData.speed = 12f;
            projectile.SetFixtureMotion(12f, new Vector2(1, 0));
            projectile.distanceElapsed = 2f; projectile.baseData.range = 8f;
            BounceProjModifier bounce = root.AddComponent<BounceProjModifier>(); bounce.numberOfBounces = -7;
            root.AddComponent<ArtfulDodgerProjectileController>();
            SpeculativeRigidbody body = root.AddComponent<SpeculativeRigidbody>(); body.projectile = projectile;
            gun.LastProjectile = projectile;
            gun.CurrentAmmo--; gun.PostProcessProjectile(projectile);
            Check(bounce.numberOfBounces == (int)fixture.controller.NumberBounces, "projectile-native-bounces-" + fixture.controller.NumberBounces);
            projectile.Start();
            if (target != null)
            {
                target.specRigidbody.OnRigidbodyCollision(new CollisionData { OtherRigidbody = body });
                Check(target.IsBroken && root.GetComponent<ArtfulDodgerProjectileController>().hitTarget, "native-target-collision-hit");
            }
            return projectile;
        }

        private void CasePaid()
        {
            Reset(); Pay(); Need(npcWinchesterGames.Count == 1, "payment-record-created");
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Paid && fixture.Gun == null, "paid-before-gun");
            Check(Fixture.Debits == 1 && fixture.player.carriedConsumables.Currency == 70, "real-nonzero-debit-once");
            Need(lastSave != null && persistCalls > 0, "debit-persisted");
            Check(lastSave.currency == 70 && lastSave.gunCount == 0 && persistCalls == 1,
                "paid-snapshot-after-debit-before-delivery-once");
            RestoreFixture(lastSave);
            Check(!fixture.camera.Active && fixture.targets.All(target => !target.IsBroken
                && !target.specRigidbody.enabled && !target.sprite.renderer.enabled), "paid-restores-inactive-room");
            Pay();
            Check(Fixture.Debits == 0 && fixture.player.carriedConsumables.Currency == 70, "paid-replay-no-debit");
            fixture.machine.Fsm.SetState("Switchboard"); Fixture.StartPending();
            Check(fixture.player.inventory.AllGuns.Count == 1 && Fixture.GunsGiven == 1, "paid-switchboard-one-gun");
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Playing && npcWinchesterGames[0].gun == fixture.Gun,
                "paid-resume-real-activation-binding");
            Check(npcGunslingTasks.Count == 0, "winchester-does-not-create-king-task");
            Reset(); fixture.player.carriedConsumables.Currency = 10; Pay();
            Check(npcWinchesterGames.Count == 0 && Fixture.Debits == 0
                && fixture.player.carriedConsumables.Currency == 10 && fixture.machine.Fsm.ActiveState.Name == "Idle",
                "insufficient-currency-no-paid-record");
        }

        private void CasePlaying(int bounces)
        {
            Reset(bounces); BeginGame(); Fire(fixture.targets[0]); Fire(fixture.targets[2]);
            fixture.targets[0].transform.position = new Vector3(150, 105);
            fixture.targets[2].transform.position = new Vector3(101, 105);
            FixtureSave saved = SaveFixture();
            Check(ReadFixture(saved).npcWinchesterGames[0].targetMask == 5, "placed-identity-before-restore");
            RestoreFixture(saved, bounces == 3); Need(fixture.Gun != null, "playing-restored-gun-present");
            Check(fixture.Gun.CurrentAmmo == 2, "playing-ammo-restored-two");
            Check(fixture.player.inventory.AllGuns.Count == 1 && fixture.Gun.DoubleWideLaserSight, "playing-one-bound-laser-gun");
            Check(fixture.camera.Active && fixture.npc.gameObject.activeInHierarchy
                && fixture.npc.renderer.enabled && fixture.npc.GetComponent<PathMover>().Paused,
                "playing-restores-camera-and-npc");
            int persisted = persistCalls;
            fixture.Gun.GetComponent<ArtfulDodgerGunController>().FixtureStart();
            Check(persistCalls == persisted && npcWinchesterGames[0].phase == NpcWinchesterPhase.Playing
                && fixture.Gun.CurrentAmmo == 2, "recovered-gun-start-does-not-replay-record");
            for (int identity = 0; identity < 4; identity++)
            {
                bool broken = identity == 0 || identity == 2;
                ArtfulDodgerTargetController target = fixture.targets[identity];
                Check(target.IsBroken == broken && target.specRigidbody.enabled == !broken
                    && target.sprite.renderer.enabled == !broken && target.ShadowRenderer.enabled == !broken
                    && target.Sparkles.activeInHierarchy == !broken && target.GetComponent<PathMover>().Paused == broken,
                    "target-identity-motion-visibility-" + identity);
            }
            Projectile shot = Fire();
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_SHOTS_FIRED) == 3, "native-gun-awake-subscription-once");
            shot.DieInAir(); fixture.player.CurrentRoom = new RoomHandler();
            fixture.Gun.GetComponent<ArtfulDodgerGunController>().FixtureUpdate();
            Check(fixture.Gun == null && !fixture.player.HighAccuracyAimMode && fixture.player.SuppressThisClick,
                "native-update-leaving-room-removes-gun");
            Check(fixture.machine.FsmVariables.GetFsmBool("SilentEnd").Value, "native-leave-room-silent-end");
        }

        private void CaseShotSameScene()
        {
            Reset(); BeginGame();
            Projectile[] live = new Projectile[3];
            for (int index = 0; index < live.Length; index++)
            {
                live[index] = Fire();
                live[index].transform.position = new Vector3(120 + index, 111, -1f);
                live[index].Direction = new Vector2(index - 1, 2);
                live[index].Speed = 9f + index;
                live[index].distanceElapsed = 1f + index;
                live[index].baseData.range = 6f + index;
                live[index].transform.eulerAngles = new Vector3(0, 0, 30f + index);
                live[index].SetFixtureMotion(9f + index, new Vector2(index - 1, 2));
            }
            float shotsBefore = GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_SHOTS_FIRED);
            FixtureSave saved = SaveFixture();
            Check(shotsBefore == 3 && npcWinchesterGames[0].shotsInFlight.Count == 3, "shot-three-live-tracked-once");
            if (npcWinchesterGames[0].shotsInFlight.Count != 3)
                throw new FixtureAssertion();
            ClientJournalJournalProbe(saved);
            ClientRecoveryBlocked = true;
            RestoreNpcWinchesterGames(new ClientJournalRestore { snapshot = ReadFixture(saved), player = fixture.player, floor = 1 });
            ClientRecoveryBlocked = false;
            Fixture.Frame(0f);
            Check(npcWinchesterGames[0].shotsInFlight.Count == 3
                && npcWinchesterGames[0].shotsInFlight.All(shot => shot.projectile != null),
                "shot-restore-recreates-all-three");
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_SHOTS_FIRED) == shotsBefore,
                "shot-restore-no-stat-increase");
            Check(npcWinchesterGames[0].shotsInFlight.Count >= 1 && npcWinchesterGames[0].lastProjectile != null,
                "shot-all-live-restored-and-last-bound");
            for (int index = 0; index < npcWinchesterGames[0].shotsInFlight.Count; index++)
            {
                Projectile projectile = npcWinchesterGames[0].shotsInFlight[index].projectile;
                Check(projectile != null && projectile.gameObject.activeInHierarchy
                    && projectile.PossibleSourceGun == fixture.Gun,
                    "shot-live-activation-" + index);
                Check(projectile.Speed == 9f + index && projectile.baseData.range == 6f + index
                    && projectile.GetComponent<BounceProjModifier>().numberOfBounces == 2,
                    "review-live-motion-preserved-" + index);
            }
            ClientRecoveryBlocked = true;
            Projectile blocked = Fire();
            Check(!blocked.gameObject.activeInHierarchy, "shot-blocked-inactive");
            ClientRecoveryBlocked = false;
        }

        private void ClientJournalJournalProbe(FixtureSave saved)
        {
            ClientRecoveryJournal journal = ReadFixture(saved);
            NpcWinchesterShot[] shots = journal.npcWinchesterGames[0].shotsInFlight.ToArray();
            Check(shots.Length == 3 && shots.All(shot => shot.gunIndex == 0 && shot.range > 5f)
                && shots.Select(shot => shot.position.x).Distinct().Count() == 3
                && shots.Count(shot => shot.last) == 1 && shots[2].last, "shot-codec-fields-roundtrip");
        }

        private void StartReward(int hits)
        {
            BeginGame();
            for (int index = 0; index < 4; index++)
            {
                Projectile shot = Fire(index < hits ? fixture.targets[index] : null);
                if (shot != null) shot.DieInAir();
            }
            if (hits == 4) fixture.controller.LateUpdate();
            else fixture.Gun.GetComponent<ArtfulDodgerGunController>().FixtureUpdate();
        }

        private void CaseWaiting()
        {
            Reset(); BeginGame();
            for (int index = 0; index < 3; index++) Fire().DieInAir();
            Projectile last = Fire();
            fixture.Gun.GetComponent<ArtfulDodgerGunController>().FixtureUpdate();
            Need(npcWinchesterGames[0].phase == NpcWinchesterPhase.Waiting, "native-last-projectile-enters-waiting");
            FixtureSave waiting = SaveFixture();
            Check(waiting.gunCount == 0 && ReadFixture(waiting).npcWinchesterGames[0].gunIndex == -1,
                "waiting-captured-after-native-gun-removal");
            float waitingBefore = npcWinchesterGames[0].waitingRemaining;
            Fixture.Frame(1f, 0.1f);
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Waiting
                && GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 0
                && Math.Abs(npcWinchesterGames[0].waitingRemaining - (waitingBefore - 0.1f)) < 0.001f,
                "native-last-projectile-wait-uses-brave-time");
            waitingBefore = npcWinchesterGames[0].waitingRemaining;
            ClientRecoveryBlocked = true; Fixture.Frame(1f, 0.1f); ClientRecoveryBlocked = false;
            Check(npcWinchesterGames[0].waitingRemaining == waitingBefore, "waiting-pauses-while-recovery-blocked");
            float savedWait = ReadFixture(waiting).npcWinchesterGames[0].waitingRemaining;
            RestoreInPlace(waiting);
            float liveWait = npcWinchesterGames[0].waitingRemaining;
            Check(savedWait < 5f && Math.Abs(liveWait - savedWait) < 0.001f && liveWait != 5f,
                "waiting-remaining-preserved-on-restore");
            Fixture.Frame();
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Waiting
                && GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 0,
                "waiting-restored-live-last-holds-reward");
            Projectile restoredLast = npcWinchesterGames[0].lastProjectile;
            Check(restoredLast != null && restoredLast.gameObject != null, "waiting-restored-last-is-live");
            restoredLast.DieInAir();
            Fixture.Frame(5f, 5f);
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Reward
                && GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 1,
                "waiting-resumes-after-restored-live-last-dies");
        }

        private void CaseWaitingCrossProcess()
        {
            Reset(); BeginGame();
            for (int index = 0; index < 3; index++) Fire().DieInAir();
            Fire();
            fixture.Gun.GetComponent<ArtfulDodgerGunController>().FixtureUpdate();
            Need(npcWinchesterGames[0].phase == NpcWinchesterPhase.Waiting, "cross-process-waiting-captured");
            Fixture.Frame(1f, 0.1f);
            FixtureSave waiting = SaveFixture();
            float savedWait = ReadFixture(waiting).npcWinchesterGames[0].waitingRemaining;
            Need(savedWait > 4f && savedWait < 5f, "cross-process-waiting-remainder-before-cut");
            RestoreFixture(waiting);
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Waiting
                && npcWinchesterGames[0].lastProjectile != null
                && npcWinchesterGames[0].shotsInFlight.Count == 1
                && npcWinchesterGames[0].shotsInFlight[0].projectile == npcWinchesterGames[0].lastProjectile,
                "cross-process-waiting-recreates-live-last-projectile");
            Projectile recreatedLast = npcWinchesterGames[0].lastProjectile;
            Check(recreatedLast != null && recreatedLast.gameObject.activeInHierarchy
                && recreatedLast.PossibleSourceGun == fixture.Gun
                && recreatedLast.baseData.range == 8f
                && recreatedLast.GetElapsedDistance() == 2f
                && recreatedLast.GetComponent<BounceProjModifier>() != null
                && recreatedLast.GetComponent<BounceProjModifier>().numberOfBounces == 2,
                "cross-process-shot-prefab-state-restored");
            Fixture.Frame(1f, 0.1f);
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Waiting
                && GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 0,
                "cross-process-waiting-does-not-settle-early");
            Check(recreatedLast != null, "cross-process-waiting-projectile-prestate");
            if (recreatedLast != null) recreatedLast.DieInAir();
            Fixture.Frame(0.1f, 0.1f);
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Reward,
                "cross-process-waiting-ends-after-projectile-dies");
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 1,
                "cross-process-waiting-native-stat-on-death");
            Check(npcWinchesterGames[0].controller.Completed
                && npcWinchesterGames[0].waitingRemaining > 0f,
                "cross-process-waiting-does-not-require-timeout");
            Fixture.Frame(6f, 6f);
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Finished
                && GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 1,
                "cross-process-waiting-settles-after-remainder");
        }

        private void CasePlayingCrossProcess()
        {
            Reset(); BeginGame();
            Projectile first = Fire(); first.transform.position = new Vector3(133, 111, -1f);
            Projectile second = Fire(); second.transform.position = new Vector3(141, 112, -1f);
            Fixture.Frame(0.1f);
            FixtureSave playing = SaveFixture();
            ClientRecoveryJournal saved = ReadFixture(playing);
            Need(saved.npcWinchesterGames[0].shotsInFlight.Count == 2
                && saved.npcWinchesterGames[0].shotsInFlight.Count(shot => shot.last) == 1
                && saved.npcWinchesterGames[0].shotsInFlight[1].last,
                "cross-process-playing-two-in-flight");
            int shotsBefore = (int)GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_SHOTS_FIRED);
            RestoreFixture(playing);
            Need(npcWinchesterGames[0].phase == NpcWinchesterPhase.Playing
                && npcWinchesterGames[0].shotsInFlight.Count == 2
                && npcWinchesterGames[0].shotsInFlight.All(shot => shot.projectile != null),
                "cross-process-playing-recreates-both");
            Check(npcWinchesterGames[0].shotsInFlight.All(shot =>
                    shot.projectile.Owner == fixture.player
                    && shot.projectile.PossibleSourceGun != null
                    && shot.projectile.PossibleSourceGun.PickupObjectId == 251)
                && npcWinchesterGames[0].shotsInFlight.Select(shot => shot.projectile.transform.position.x)
                    .Distinct().Count() == 2,
                "cross-process-playing-prefab-owner-position");
            Check(npcWinchesterGames[0].lastProjectile == npcWinchesterGames[0].shotsInFlight[1].projectile
                && (int)GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_SHOTS_FIRED) == shotsBefore,
                "cross-process-playing-actual-last-and-no-shot-stat");
            Check(npcWinchesterGames[0].shotsInFlight.All(shot =>
                    Math.Abs(shot.projectile.GetElapsedDistance() - 2f) < 0.001f
                    && shot.projectile.baseData.range > 5f
                    && shot.projectile.GetComponent<BounceProjModifier>() != null
                    && shot.projectile.GetComponent<BounceProjModifier>().numberOfBounces == 2),
                "cross-process-playing-distance-and-range-restored");
        }

        private void CaseReviewWaiting()
        {
            foreach (bool timeout in new[] { false, true })
            {
                Reset(); BeginGame();
                for (int index = 0; index < 3; index++) Fire().DieInAir();
                Fire();
                fixture.Gun.GetComponent<ArtfulDodgerGunController>().FixtureUpdate();
                FixtureSave saved = SaveFixture();
                RestoreFixture(saved);
                Need(npcWinchesterGames[0].lastProjectile != null, "review-wait-live-before-cut");
                ClientRecoveryBlocked = true;
                float remaining = npcWinchesterGames[0].waitingRemaining;
                Fixture.Frame(1f, 1f);
                Check(npcWinchesterGames[0].waitingRemaining == remaining
                    && !fixture.controller.Completed, "review-wait-block-pauses");
                ClientRecoveryBlocked = false;
                if (timeout)
                {
                    Fixture.Frame(remaining + 0.1f, remaining + 0.1f);
                    Fixture.Frame(0f);
                    Check(fixture.controller.Completed && npcWinchesterGames[0].lastProjectile != null,
                        "review-wait-timeout-exits-with-live-projectile");
                }
                else
                {
                    npcWinchesterGames[0].lastProjectile.DieInAir();
                    Fixture.Frame(0.01f);
                    Check(fixture.controller.Completed && npcWinchesterGames[0].waitingRemaining > 0f,
                        "review-wait-destroyed-exits-with-time-remaining");
                }
                Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 1,
                    "review-wait-single-settlement");
            }
        }

        private void CaseReviewPlayingLast()
        {
            foreach (bool lastSurvives in new[] { true, false })
            {
                Reset(); BeginGame();
                Fire();
                Projectile last = Fire();
                if (!lastSurvives) last.DieInAir();
                FixtureSave saved = SaveFixture();
                Check(ReadFixture(saved).npcWinchesterGames[0].shotsInFlight.Count(shot => shot.last)
                    == (lastSurvives ? 1 : 0), "review-playing-last-captured");
                RestoreFixture(saved);
                fixture.player.CurrentRoom = new RoomHandler();
                fixture.Gun.GetComponent<ArtfulDodgerGunController>().FixtureUpdate();
                if (lastSurvives)
                {
                    Check(!fixture.controller.Completed && npcWinchesterGames[0].lastProjectile != null,
                        "review-playing-leave-keeps-live-last");
                    Projectile restored = npcWinchesterGames[0].shotsInFlight.Last().projectile;
                    restored.DieInAir();
                    Fixture.Frame(0.01f);
                    Check(fixture.controller.Completed, "review-playing-leave-settles-on-last-death");
                }
                else Check(fixture.controller.Completed, "review-playing-does-not-substitute-older-shot");
                Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_SHOTS_FIRED) == 2,
                    "review-playing-rebinding-does-not-count-shot");
            }
        }

        private void CaseReviewProjectileStart()
        {
            Reset(); BeginGame();
            fixture.player.stats.AdditionalBounces = 2f;
            Projectile shot = Fire();
            shot.Speed = 19f;
            shot.SendInDirection(new Vector2(0, 1), false);
            shot.GetComponent<BounceProjModifier>().numberOfBounces = 3;
            FixtureSave saved = SaveFixture();
            RestoreFixture(saved);
            Projectile restored = npcWinchesterGames[0].shotsInFlight[0].projectile;
            Fixture.Frame(0f);
            Check(restored.gameObject.scene.IsValid() && restored.ScheduledStarts == 1,
                "review-start-deferred-start-actually-scheduled");
            Check(restored.StartCalls == 1, "review-start-native-initialization-once");
            Check(restored.Speed == 19f, "review-start-speed-preserved-after-deferred-start");
            Check(restored.GetComponent<BounceProjModifier>().numberOfBounces == 3,
                "review-start-bounces-preserved-after-owner-postprocess");
            Check(Math.Abs(restored.Direction.x) < 0.001f && Math.Abs(restored.Direction.y - 1f) < 0.001f
                && restored.specRigidbody.Velocity.y == 19f && restored.GetElapsedDistance() == 2f
                && restored.baseData.range == 8f && restored.Shooter == fixture.player.specRigidbody,
                "review-start-direction-distance-range-and-shooter");
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_SHOTS_FIRED) == 1,
                "review-start-no-refire-stat");
        }

        private void CaseLongFrameReward()
        {
            Reset(); StartReward(1);
            Need(npcWinchesterGames[0].rewardStep == 1, "long-frame-start-at-success-delay");
            Fixture.Frame(0.3f, 0.05f);
            Check(npcWinchesterGames[0].rewardStep == 2 && Fixture.RewardEvents.Count == 1,
                "reward-quarter-second-uses-time-delta-not-brave-cap");
        }

        private void CaseReward(int hits, int step)
        {
            Reset(); StartReward(hits);
            if (step == 2) Fixture.Frames(8); else Fixture.Frame(0.05f);
            Need(npcWinchesterGames[0].phase == NpcWinchesterPhase.Reward && npcWinchesterGames[0].rewardStep == step,
                "reward-native-step-" + step);
            FixtureSave saved = SaveFixture();
            float remaining = ReadFixture(saved).npcWinchesterGames[0].rewardRemaining;
            if (step != 2) Check(remaining > 0f && remaining < 0.25f, "reward-partial-wait-captured");
            RestoreFixture(saved);
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 1, "reward-played-not-repeated");
            if (step == 2)
            {
                Check(fixture.machine.Fsm.ActiveState.Name == "Successfully Hit Target", "step2-local-dialogue-resumed");
                Check(Fixture.RewardEvents.Count == 1, "step2-no-rebroadcast");
            }
            else { Fixture.Frame(0.01f); Check(Fixture.RewardEvents.Count == 0, "remaining-wait-not-skipped"); }
            Fixture.Frames(10);
            string expectedText = hits == 0 ? "#DODGER_FAILURE_01" : hits == 4 ? "#DODGER_GREAT_VICTORY_01"
                : hits == 3 ? "#DODGER_GOOD_VICTORY_01" : "#DODGER_VICTORY_01";
            string expectedAnim = hits == 0 ? "laugh" : hits == 4 ? "bow" : "clap";
            Check(fixture.machine.FsmVariables.GetFsmString("VictoryTextKey").Value == expectedText
                && fixture.machine.FsmVariables.GetFsmString("VictoryAnim").Value == expectedAnim, "reward-text-and-animation-restored");
            Check(fixture.machine.FsmVariables.GetFsmString("VictoryTextKey2").Value == (hits == 0 ? "#DODGER_FAILURE_02" : ""),
                "reward-second-text-restored");
            Check(Fixture.RewardEvents.Count == 1 && Fixture.RewardEvents[0] == (hits == 0 ? "ArtfulDodgerFailure" : "ArtfulDodgerSuccess"),
                "reward-event-exactly-once");
            Check(fixture.machine.Fsm.ActiveState.Name == "Successfully Hit Target", "reward-dialogue-state");
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 1, "reward-played-final-once");
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_ACED) == (hits == 4 ? 1 : 0)
                && GameStatsManager.Instance.FlagWrites == (hits == 4 ? 1 : 0), "reward-ace-and-flag-once");
            if (hits == 0)
            {
                Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Finished
                    && fixture.targets.All(target => target.IsBroken), "zero-finished-all-targets-disappeared");
                FixtureSave finished = SaveFixture();
                Check(ReadFixture(finished).npcWinchesterGames[0].score == 0, "finished-zero-score-not-mask-fifteen");
                RestoreFixture(finished);
                Check(npcWinchesterGames[0].score == 0 && fixture.machine.Fsm.ActiveState.Name == "Successfully Hit Target",
                    "finished-failure-dialogue-restored");
            }
            fixture.machine.Fsm.Event("dialogue-finished"); Fixture.Frames(8);
            Check(Fixture.Chests.Count == (hits == 0 ? 0 : 1), "reward-chest-count-for-hits-" + hits);
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Finished && npcWinchesterGames[0].score == hits, "finished-original-score");
            Check(fixture.player.inventory.AllGuns.Count == 0, "reward-native-removes-gun");
            RestoreFixture(SaveFixture()); Fixture.Frames(8);
            Check(fixture.machine.FsmVariables.GetFsmString("currentMode").Value == "modeComplete"
                && fixture.machine.Fsm.SuppressGlobalTransitions, "mode-complete-restored-with-transitions-suppressed");
            CheckTerminalMachine();
            Check(fixture.npc.gameObject.activeInHierarchy && !fixture.npc.renderer.enabled
                && !fixture.npc.specRigidbody.enabled, "mode-complete-hides-npc-renderer-and-body");
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 1 && Fixture.RewardEvents.Count == 1,
                "finished-no-stat-or-event-replay");
        }

        private void CaseFinished(int hits)
        {
            Reset(); StartReward(hits); Fixture.Frames(8);
            fixture.machine.Fsm.Event("dialogue-finished"); Fixture.Frames(8);
            Need(Fixture.Chests.Count == 1, "finished-native-chest-created");
            Chest chest = Fixture.Chests[0];
            Check(chest.name.StartsWith(hits == 1 ? "D" : "A"), "native-chest-tier");
            Need(npcWinchesterGames[0].phase == NpcWinchesterPhase.Finished, "finished-before-restore");
            RestoreFixture(SaveFixture()); Fixture.Frames(8);
            CheckTerminalMachine();
            Check(npcWinchesterGames[0].phase == NpcWinchesterPhase.Finished
                && npcWinchesterGames[0].score == hits && fixture.controller.Completed, "finished-core-state-restored");
            Check(fixture.targets.All(target => target.IsBroken && !target.specRigidbody.enabled
                && !target.sprite.renderer.enabled && target.GetComponent<PathMover>().Paused), "finished-targets-inactive");
            fixture.controller.LateUpdate(); TickNpcWinchesterGames(); Fixture.Frames(8);
            Check(Fixture.ChestsSpawned == 0, "finished-core-does-not-spawn-another-reward");
            Check(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 1
                && GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_ACED) == (hits == 4 ? 1 : 0)
                && Fixture.RewardEvents.Count == 1, "finished-no-stat-or-event-replay");
            Check(fixture.Gun == null && Fixture.Debits == 0 && fixture.player.carriedConsumables.Currency == 70, "finished-no-gun-or-charge");
        }

        private void CheckTerminalMachine()
        {
            Check(fixture.machine.Fsm.ActiveState.Name == "Outro", "mode-complete-restores-outro");
            Teleport teleport = fixture.machine.Fsm.States.First(state => state.Name == "Outro").Actions.OfType<Teleport>().Single();
            Check(!teleport.Enabled && teleport.EnterCount == 0, "mode-complete-disables-teleport-before-entry");
            foreach (string signal in new[] { "ArtfulDodgerSuccess", "ArtfulDodgerFailure", "modeGame" })
            {
                fixture.machine.Fsm.Event(signal);
                Check(fixture.machine.Fsm.ActiveState.Name == "Outro", "terminal-event-does-not-reenter-" + signal);
            }
        }

        private void IteratorContract()
        {
            foreach (int hits in new[] { 0, 1, 4 })
            {
                Reset(); NpcWinchesterRoomFsm.SetValue(fixture.controller, fixture.machine.Fsm);
                fixture.controller.gamePlayingPlayer = fixture.player;
                for (int index = 0; index < hits; index++) fixture.targets[index].ExplodeJoyously();
                IEnumerator routine = fixture.controller.HandleReward(); Need(routine.MoveNext(), "unpatched-native-first-yield");
                FieldInfo state = AccessTools.Field(routine.GetType(), "$PC");
                FieldInfo score = AccessTools.Field(routine.GetType(), "<numBroken>__0");
                Need(state != null && score != null, "mono-iterator-field-contract");
                Need((int)state.GetValue(routine) == (hits == 0 ? 3 : 1)
                    && (int)score.GetValue(routine) == hits && routine.Current is WaitForSeconds, "mono-state-delay-mapping-" + hits);
                if (hits > 0)
                {
                    Need(routine.MoveNext() && (int)state.GetValue(routine) == 2 && routine.Current == null, "mono-state-two-after-broadcast");
                    fixture.machine.FsmVariables.GetFsmBool("ShouldSpawnChest").Value = true;
                }
                Need(!routine.MoveNext() && (int)state.GetValue(routine) == -1, "mono-terminal-state-mapping");
                foreach (int resume in hits == 0 ? new[] { 3 } : new[] { 1, 2 })
                {
                    Reset(); NpcWinchesterRoomFsm.SetValue(fixture.controller, fixture.machine.Fsm);
                    NpcWinchesterRoomReward.SetValue(fixture.controller, true);
                    fixture.controller.gamePlayingPlayer = fixture.player;
                    fixture.machine.FsmVariables.GetFsmBool("ShouldSpawnChest").Value = true;
                    IEnumerator restored = fixture.controller.HandleReward();
                    state.SetValue(restored, resume); score.SetValue(restored, hits);
                    Need(!restored.MoveNext(), "mono-resume-skips-initial-guard-" + resume);
                    Need(GameStatsManager.Instance.Get(TrackedStats.WINCHESTER_GAMES_PLAYED) == 0
                        && GameStatsManager.Instance.FlagWrites == 0, "mono-resume-skips-stat-prefix-" + resume);
                    Need(Fixture.RewardEvents.Count == (resume == 2 ? 0 : 1), "mono-resume-event-position-" + resume);
                    Need(Fixture.Chests.Count == (hits == 0 ? 0 : 1), "mono-resume-saved-score-" + hits);
                }
            }
        }

        private static IEnumerator SchedulerNested(List<string> trace)
        {
            trace.Add("nested-first");
            yield return new WaitForSeconds(0.25f);
            trace.Add("nested-resumed");
        }

        private static IEnumerator SchedulerOuter(List<string> trace)
        {
            trace.Add("outer-first");
            yield return SchedulerNested(trace);
            trace.Add("outer-resumed");
            yield return null;
            trace.Add("outer-end");
        }

        private void SchedulerContract()
        {
            Fixture.Reset();
            List<string> trace = new List<string>();
            Fixture.StartRoutine(SchedulerOuter(trace), null);
            Need(trace.SequenceEqual(new[] { "outer-first", "nested-first" }), "scheduler-nested-synchronous-first-yield");
            Fixture.Frame(0.1f);
            Need(trace.Count == 2, "scheduler-wait-does-not-skip");
            Fixture.Frame(0.16f);
            Need(trace.SequenceEqual(new[] { "outer-first", "nested-first", "nested-resumed", "outer-resumed" }),
                "scheduler-nested-completion-resumes-parent-same-frame");
            Fixture.Frame();
            Need(trace.Last() == "outer-end" && Fixture.Routines.Count == 0, "scheduler-null-waits-next-frame");
        }

        public static int Main(string[] args)
        {
            string selected = args.Length == 0 ? "all" : args[0];
            bool winchesterFirst = args.Length > 1 && args[1] == "winchester-first";
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Run("scheduler-contract", plugin.SchedulerContract);
            Run("iterator-contract", plugin.IteratorContract);
            if (failures == 0 && errors == 0)
            {
                Harmony harmony = new Harmony("etgm.fixture.winchester");
                try
                {
                    if (winchesterFirst) plugin.InstallNpcWinchesterHooks(harmony);
                    harmony.Patch(AccessTools.Method(typeof(TakeConsumable), "OnEnter"),
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunslingPaymentPrefix"),
                        transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunslingPaymentTranspiler"));
                    if (!winchesterFirst) plugin.InstallNpcWinchesterHooks(harmony);
                    Run("harmony-install", delegate {
                        var patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(TakeConsumable), "OnEnter"));
                        Need(patches != null && patches.Transpilers.Count == 1
                            && patches.Transpilers[0].PatchMethod.Name == "NpcGunslingPaymentTranspiler"
                            && patches.Prefixes.Count(patch => patch.PatchMethod.Name == "NpcWinchesterPaymentPrefix") == 1
                            && patches.Prefixes.Count(patch => patch.PatchMethod.Name == "NpcGunslingPaymentPrefix") == 1,
                            "actual-payment-double-patch-" + (winchesterFirst ? "winchester-first" : "gunsling-first"));
                    });
                    if (selected == "all" || selected == "paid") Run("paid", plugin.CasePaid);
                    if (selected == "all" || selected == "review-wait") Run("review-wait", plugin.CaseReviewWaiting);
                    if (selected == "all" || selected == "review-last") Run("review-last", plugin.CaseReviewPlayingLast);
                    if (selected == "all" || selected == "review-start") Run("review-start", plugin.CaseReviewProjectileStart);
                    if (selected == "review-live") Run("review-live", plugin.CaseShotSameScene);
                    if (selected == "all" || selected == "playing")
                    {
                        foreach (int bounces in new[] { 2, 3 }) Run("playing-" + bounces, delegate { plugin.CasePlaying(bounces); });
                        Run("waiting", plugin.CaseWaiting);
                        Run("waiting-cross-process", plugin.CaseWaitingCrossProcess);
                        Run("playing-cross-process", plugin.CasePlayingCrossProcess);
                        Run("shot-same-scene", plugin.CaseShotSameScene);
                    }
                    if (selected == "all" || selected == "reward")
                    {
                        foreach (int hits in new[] { 0, 1, 2, 3, 4 })
                            foreach (int step in hits == 0 ? new[] { 3 } : new[] { 1, 2 })
                                Run("reward-" + hits + "-step-" + step, delegate { plugin.CaseReward(hits, step); });
                        Run("reward-long-frame", plugin.CaseLongFrameReward);
                    }
                    if (selected == "all" || selected == "finished")
                        foreach (int hits in new[] { 1, 4 })
                            Run("finished-" + hits, delegate { plugin.CaseFinished(hits); });
                }
                catch (Exception error) { errors++; Console.WriteLine("ERROR harmony: " + error); }
                finally { harmony.UnpatchSelf(); }
            }
            Console.WriteLine("NPC-WINCHESTER cases=" + cases + " checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
