using System;
using System.Collections;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted, IsClient;
        private static int checks;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("FAIL " + name);
            Console.WriteLine("PASS " + name);
        }

        private static PlayerController Fresh(string role)
        {
            Instance = role == "absent" ? null : new EtgMultiplayerPlugin {
                sessionStarted = role == "host" || role == "client", IsClient = role == "client" || role == "offline" };
            PlayerController player = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = player, SecondaryPlayer = new PlayerController() };
            GameManager.saves = 0; AkSoundEngine.stops = 0;
            GameStatsManager.Instance = new GameStatsManager();
            Pixelator.Instance = new Pixelator(); GameUIRoot.Instance = new GameUIRoot();
            return player;
        }

        private static void TestHell()
        {
            foreach (string role in new[] { "client", "host", "offline", "absent" })
                foreach (bool frame in new[] { false, true })
                    foreach (bool? cryo in new bool?[] { null, false, true })
                    {
                        PlayerController player = Fresh(role);
                        HellDragZoneController zone = new HellDragZoneController(cryo, true);
                        if (!frame) GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
                        int otherTriggerCalls = 0;
                        SpeculativeRigidbody.OnTriggerDelegate otherTrigger = delegate { otherTriggerCalls++; };
                        zone.specRigidbody.OnEnterTrigger += otherTrigger;
                        SpeculativeRigidbody.OnTriggerDelegate beforeTrigger = zone.specRigidbody.OnEnterTrigger;
                        string label = role + "/" + (frame ? "frame" : "entered") + "/cryo=" + cryo;
                        if (frame) zone.Frame(player); else zone.Enter(player);
                        bool blocked = role == "client" && cryo != true;
                        if (!frame)
                            Check(otherTriggerCalls == 1 && (blocked
                                ? ReferenceEquals(zone.specRigidbody.OnEnterTrigger, beforeTrigger)
                                : zone.specRigidbody.OnEnterTrigger == otherTrigger),
                                "COOP Hell client rejection retains trigger delegate and native admission removes only itself " + label);
                        if (blocked)
                        {
                            Check(player.CurrentInputState == PlayerInputState.AllInput && player.IsVisible
                                && player.effects == 0 && zone.coroutineStarts == 0 && zone.HoleActive && !zone.HoleObject.activeSelf
                                && !player.specRigidbody.CapVelocity && player.specRigidbody.Velocity.x == 3f,
                                "Hell client rejection precedes hole input VFX and velocity side effects " + label);
                            zone.DrainFixtureCoroutines();
                            Check(GameManager.saves == 0 && GameManager.Instance.nextLoads == 0
                                && GameManager.Instance.menuLoads == 0 && Pixelator.Instance.fades == 0,
                                "Hell rejected trigger cannot save or load " + label);
                            continue;
                        }
                        Check(player.CurrentInputState == PlayerInputState.NoInput && player.IsVisible && player.effects == 1
                            && player.specRigidbody.CapVelocity && player.specRigidbody.Velocity.x == 0f
                            && player.specRigidbody.Velocity.y == 0f && zone.coroutineStarts == (frame ? 1 : 2)
                            && zone.HoleActive == !frame && zone.HoleObject.activeSelf == !frame,
                            "real Hell trigger and GrabPlayer enter native coroutine " + label);
                        tk2dBaseSprite effect = player.lastEffect.effectSprite;
                        Check(effect.depthUpdates == 2 && effect.attachParent == null && !effect.IsPerpendicular
                            && effect.HeightOffGround == 1f && effect.usesOverrideMaterial && effect.renderer.material.shader != null,
                            "real Hell GrabPlayer configures effect " + label);
                        zone.DrainFixtureCoroutines();
                        Check(!player.IsVisible && !player.specRigidbody.CapVelocity && Pixelator.Instance.fades == 1
                            && GameManager.saves == 1 && GameManager.savedTileset == GlobalDungeonData.ValidTilesets.HELLGEON,
                            "real HandleGrabbyGrab hides player and requests native save " + label);
                        Check(GameManager.Instance.menuLoads == (cryo == true ? 1 : 0)
                            && GameManager.Instance.nextLoads == (cryo == true ? 0 : 1)
                            && (cryo == true ? GameManager.Instance.menuMain && GameManager.Instance.menuUnload
                                && GameManager.Instance.menuDelay == 0.6f && AkSoundEngine.stops == 1
                                : GameManager.Instance.nextDelay == 0.5f && AkSoundEngine.stops == 0),
                            "Hell Cryo remains menu exit and normal remains next floor " + label);
                    }
        }

        private static void TestSecret()
        {
            foreach (string role in new[] { "client", "host", "offline", "absent" })
                foreach (bool flight in new[] { false, true })
                {
                    PlayerController player = Fresh(role); player.IsFlying = true;
                    SecretFloorInteractableController entry = new SecretFloorInteractableController("ss_resourcefulrat", false);
                    if (flight) { entry.Flight(player); entry.Flight(player); entry.Flight(player); }
                    else entry.Interact(player);
                    bool blocked = role == "client";
                    Check(GameManager.Instance.customLoads == (blocked ? 0 : 1)
                        && (blocked || GameManager.Instance.loadedScene == "ss_resourcefulrat")
                        && entry.Loading == (flight && !blocked)
                        && entry.HoverTime == (flight && !blocked ? 0.75f : 0f),
                        "Secret entry rejects client before hover loading or loader side effects " + role + "/" + flight);
                    Check(player.CurrentInputState == PlayerInputState.AllInput && player.IsVisible && GameManager.saves == 0,
                        "Secret entry preserves unrelated player and save state " + role + "/" + flight);
                }

            foreach (bool flight in new[] { false, true })
            {
                PlayerController player = Fresh("client"); player.IsFlying = true;
                SecretFloorInteractableController entry = new SecretFloorInteractableController("ss_resourcefulrat", true);
                if (flight) { entry.Flight(player); entry.Flight(player); entry.Flight(player); }
                else entry.Interact(player);
                Check(GameManager.Instance.customLoads == 0 && !entry.Loading && entry.HoverTime == 0f
                    && GameManager.saves == 0 && GameManager.Instance.menuLoads == 0,
                    "client Cryo still rejects Secret flight and interact before route side effects " + flight);
                entry.Enter(player);
                Check(player.LevelToLoadOnPitfall == "midgamesave",
                    "client Cryo trigger retains save marker after rejected entry " + flight);
                entry.Remain(player);
                Check(entry.coroutineStarts == 1 && !entry.Loading && GameManager.saves == 0,
                    "client Cryo remain can start after rejected entry " + flight);
                entry.DrainFixtureCoroutines();
                Check(entry.Loading && entry.HoverTime == 0f && GameManager.saves == 1
                    && GameManager.savedTileset == GlobalDungeonData.ValidTilesets.SEWERGEON
                    && GameManager.Instance.menuLoads == 1 && GameManager.Instance.menuMain && GameManager.Instance.menuUnload
                    && GameManager.Instance.menuDelay == 1.5f && GameManager.Instance.customLoads == 0
                    && GameManager.Instance.nextLoads == 0 && player.LevelToLoadOnPitfall == "midgamesave",
                    "client Cryo save and menu remain reachable after rejected flight or interact " + flight);
            }

            foreach (bool flight in new[] { false, true })
            {
                PlayerController player = Fresh("host"); player.IsFlying = true;
                SecretFloorInteractableController entry = new SecretFloorInteractableController("tt_sewer", false);
                entry.WorldLocks.Add(new InteractableLock { IsLocked = true });
                if (flight) { entry.Flight(player); entry.Flight(player); entry.Flight(player); }
                else entry.Interact(player);
                Check(GameManager.Instance.customLoads == 0 && !entry.Loading && entry.HoverTime == 0f,
                    "host Secret entry retains native lock prerequisite " + flight);
            }

            foreach (string role in new[] { "client", "host", "offline", "absent" })
                foreach (bool cryo in new[] { false, true })
                {
                    PlayerController player = Fresh(role); player.IsFlying = true;
                    SecretFloorInteractableController entry = new SecretFloorInteractableController("ss_resourcefulrat", cryo);
                    entry.Enter(player);
                    Check(player.LevelToLoadOnPitfall == (cryo ? "midgamesave" : "ss_resourcefulrat"),
                        "native Secret trigger still authors pitfall destination " + role + "/" + cryo);
                    entry.Remain(player);
                    Check(entry.coroutineStarts == 1 && GameManager.saves == 0 && !entry.Loading,
                        "Secret remain uses real one-frame deferred check " + role + "/" + cryo);
                    entry.DrainFixtureCoroutines();
                    Check(entry.Loading == cryo && GameManager.saves == (cryo ? 1 : 0)
                        && GameManager.Instance.menuLoads == (cryo ? 1 : 0) && GameManager.Instance.customLoads == 0
                        && GameManager.Instance.nextLoads == 0 && Pixelator.Instance.fades == (cryo ? 1 : 0),
                        "real Secret remain coroutine preserves Cryo exit without ordinary floor load " + role + "/" + cryo);
                    if (cryo)
                        Check(player.LevelToLoadOnPitfall == "midgamesave" && GameManager.Instance.menuMain
                            && GameManager.Instance.menuUnload && GameManager.Instance.menuDelay == 1.5f
                            && GameUIRoot.Instance.hides == 1 && GameUIRoot.Instance.lowerToggles == 1
                            && AkSoundEngine.stops == 1 && player.specRigidbody.Velocity.x == 0f,
                            "Secret Cryo retains UI save-menu and pitfall marker " + role);
                    entry.Exit(player);
                    Check(player.LevelToLoadOnPitfall == string.Empty, "native Secret exit clears destination " + role + "/" + cryo);
                }
        }

        private static void TestFall()
        {
            foreach (string role in new[] { "client", "host", "offline", "absent" })
                foreach (string destination in new[] { null, string.Empty, "tt_sewer", "ss_resourcefulrat", "midgamesave", "MIDGAMESAVE" })
                {
                    PlayerController player = Fresh(role);
                    GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
                    PlayerController other = GameManager.Instance.SecondaryPlayer;
                    player.LevelToLoadOnPitfall = destination;
                    int pitEvents = 0; player.OnPitfall = delegate { pitEvents++; };
                    string expected = role == "client" && destination != "midgamesave" ? string.Empty : destination;
                    player.ExerciseFall();
                    Check(player.baseFallCalls == 1 && player.IsFalling && pitEvents == 1 && GameStatsManager.Instance.pitStats == 1
                        && player.CurrentInputState == PlayerInputState.NoInput && !player.healthHaver.IsVulnerable
                        && player.healthHaver.flashEnds == 1 && player.fixtureFallRoutines == 1,
                        "complete Fall retains base fall callbacks stats and coroutine " + role + "/" + destination);
                    Check((string.IsNullOrEmpty(expected) ? string.IsNullOrEmpty(player.CachedDestination) : player.CachedDestination == expected)
                        && player.LevelToLoadOnPitfall == string.Empty
                        && other.CurrentInputState == (string.IsNullOrEmpty(expected) ? PlayerInputState.AllInput : PlayerInputState.NoInput)
                        && Pixelator.Instance.fades == (string.IsNullOrEmpty(expected) ? 0 : 1)
                        && GameUIRoot.Instance.hides == (string.IsNullOrEmpty(expected) ? 0 : 1),
                        "transpiled Fall filters both reads before peer lock cache and UI " + role + "/" + destination);
                    player.DrainFixtureCoroutines();
                    bool localReturn = string.IsNullOrEmpty(expected);
                    bool damage = string.IsNullOrEmpty(destination);
                    Check(player.healthHaver.damageCalls == (damage ? 1 : 0)
                        && player.fixturePitReturns == (localReturn ? 1 : 0)
                        && player.healthHaver.health == (damage ? 5.5f : 6f)
                        && GameManager.Instance.customLoads == (!localReturn && expected != "midgamesave" ? 1 : 0)
                        && (localReturn || expected == "midgamesave" || GameManager.Instance.loadedScene == expected)
                        && player.CurrentInputState == PlayerInputState.AllInput && !player.IsFalling,
                        "native FallDownCR and PitRespawn exempt only special entry and retain ordinary damage return " + role + "/" + destination);
                }

            foreach (string role in new[] { "client", "host", "offline", "absent" })
                foreach (PrototypeDungeonRoom.RoomSpecialSubCategory shop in new[] {
                    PrototypeDungeonRoom.RoomSpecialSubCategory.STANDARD_SHOP, PrototypeDungeonRoom.RoomSpecialSubCategory.WEIRD_SHOP })
                {
                    PlayerController player = Fresh(role);
                    GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
                    GameManager.Instance.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.CATACOMBGEON;
                    player.CurrentRoom.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.SPECIAL;
                    player.CurrentRoom.area.PrototypeRoomSpecialSubcategory = shop;
                    player.ExerciseFall();
                    Check(player.CachedDestination == (role == "client" ? string.Empty : "tt_nakatomi")
                        && GameManager.Instance.SecondaryPlayer.CurrentInputState == (role == "client" ? PlayerInputState.AllInput : PlayerInputState.NoInput),
                        "Fall internal Nakatomi assignment is filtered at read sites " + role + "/" + shop);
                    player.DrainFixtureCoroutines();
                    Check(GameManager.Instance.customLoads == (role == "client" ? 0 : 1)
                        && player.healthHaver.damageCalls == 0
                        && (role == "client" ? player.fixturePitReturns == 1 : GameManager.Instance.loadedScene == "tt_nakatomi"),
                        "Nakatomi route respects authority after fixture completion " + role + "/" + shop);
                }

            foreach (string role in new[] { "client", "host", "offline", "absent" })
            {
                PlayerController player = Fresh(role);
                RoomHandler source = player.CurrentRoom, target = new RoomHandler();
                int transfers = 0; source.TargetPitfallRoom = target; target.OnTargetPitfallRoom = delegate { transfers++; };
                if (role == "client") player.LevelToLoadOnPitfall = "ss_resourcefulrat";
                player.ExerciseFall();
                Check(ReferenceEquals(source.TargetPitfallRoom, target) && player.baseFallCalls == 1 && player.fixtureFallRoutines == 1,
                    "Fall leaves same-floor TargetPitfallRoom available " + role);
                player.DrainFixtureCoroutines();
                Check(ReferenceEquals(player.CurrentRoom, target) && transfers == 1 && player.fixtureRoomTransfers == 1
                    && player.fixturePitReturns == 0 && player.healthHaver.damageCalls == 0 && GameManager.Instance.customLoads == 0,
                    "fixture completion retains same-floor room transfer without level route " + role);
            }

            foreach (bool alreadyFalling in new[] { false, true })
            {
                PlayerController player = Fresh("client");
                player.SetAlreadyFalling(alreadyFalling); player.IsDodgeRolling = !alreadyFalling; player.DodgeRollIsBlink = true;
                player.ExerciseFall();
                Check(player.baseFallCalls == 0 && player.coroutineStarts == 0 && GameStatsManager.Instance.pitStats == 0,
                    "Fall retains original falling and blink early exits " + alreadyFalling);
            }
        }

        private static void TestSpecialReturn()
        {
            foreach (string destination in new[] { "tt_sewer", "tt_nakatomi", "ss_resourcefulrat" })
                foreach (int armor in new[] { 0, 2 })
                    foreach (bool crest in new[] { false, true })
                    {
                        PlayerController player = Fresh("client");
                        player.healthHaver.Armor = armor;
                        if (crest) new CathedralCrestItem().Pickup(player);
                        float startingArmor = player.healthHaver.Armor;
                        int received = 0;
                        player.OnReceivedDamage += delegate { received++; };
                        player.LevelToLoadOnPitfall = destination;
                        player.SetCachedPosition(Vector2.zero);
                        player.UseArmorlessAnim = armor == 0;
                        RoomHandler room = player.CurrentRoom;
                        player.ExerciseFall();
                        Check(!player.specRigidbody.CollideWithTileMap && !player.specRigidbody.CollideWithOthers,
                            "special uses actual falling collision phase " + destination + "/" + armor + "/" + crest);
                        player.DrainFixtureCoroutines();
                        Check(player.healthHaver.health == 6f && player.healthHaver.Armor == startingArmor
                            && received == 0 && player.healthHaver.HasCrest == crest && player.removedPassiveId == -1
                            && !player.ImmuneToPits.value && clientSpecialPitScope == null,
                            "special preserves health armor native crest subscription and no persistent immunity " + destination + "/" + armor + "/" + crest);
                        Check(ReferenceEquals(player.CurrentRoom, room) && room.landingSearches == 1
                            && player.transform.position.x == 12f && player.transform.position.y == 13f
                            && player.specRigidbody.CollideWithTileMap && player.specRigidbody.CollideWithOthers
                            && player.specRigidbody.reinitializations == 1 && player.specRigidbody.Velocity.x == 0f
                            && player.specRigidbody.Velocity.y == 0f && player.sprite.renderer.enabled
                            && player.spriteAnimator.CurrentClip == (player.UseArmorlessAnim ? "pitfall_return_armorless" : "pitfall_return")
                            && player.CurrentInputState == PlayerInputState.AllInput && !player.IsFalling
                            && !player.FixtureInterrupted && !player.FixtureAnimating && player.fixturePitReturns == 1
                            && GameManager.Instance.customLoads == 0 && GameManager.saves == 0 && Pixelator.Instance.fades == 0,
                            "special retains native safe current-floor landing animation collision input and wait " + destination + "/" + armor + "/" + crest);
                        player.ExerciseFall();
                        player.DrainFixtureCoroutines();
                        Check(player.healthHaver.damageCalls == 1 && received == 1
                            && player.healthHaver.health == (startingArmor == 0f ? 5.5f : 6f)
                            && player.healthHaver.Armor == Math.Max(0f, startingArmor - 1f)
                            && !player.healthHaver.HasCrest && player.removedPassiveId == (crest ? 305 : -1)
                            && player.fixturePitReturns == 2 && !player.ImmuneToPits.value && clientSpecialPitScope == null,
                            "next ordinary fall hurts armor or health and runs real CathedralCrestItem.PlayerDamaged " + destination + "/" + armor + "/" + crest);
                    }

            PlayerController immune = Fresh("client");
            immune.ImmuneToPits.value = true;
            immune.LevelToLoadOnPitfall = "tt_sewer";
            immune.ExerciseFall(); immune.DrainFixtureCoroutines();
            immune.ExerciseFall(); immune.DrainFixtureCoroutines();
            Check(immune.ImmuneToPits.value && immune.healthHaver.damageCalls == 0 && immune.fixturePitReturns == 2,
                "existing native ImmuneToPits remains effective and unmodified");

            PlayerController cellPlayer = Fresh("client");
            RoomHandler cellTarget = new RoomHandler();
            GameManager.Instance.Dungeon.data.cell.targetPitfallRoom = cellTarget;
            cellPlayer.ExerciseFall(); cellPlayer.DrainFixtureCoroutines();
            Check(ReferenceEquals(cellPlayer.CurrentRoom, cellTarget) && cellPlayer.fixtureRoomTransfers == 1
                && cellPlayer.fixturePitReturns == 0 && cellPlayer.healthHaver.damageCalls == 0,
                "actual GetCurrentCellPitfallTarget retains same-floor cell route");
        }

        private static void TestSpecialScope()
        {
            PlayerController player = Fresh("client");
            PlayerController other = GameManager.Instance.SecondaryPlayer;
            player.LevelToLoadOnPitfall = "tt_sewer";
            bool sawScopedRead = false;
            int returnResumes = 0;
            player.spriteAnimator.onIsPlaying = delegate(string clip) {
                if (clip != "pitfall_return") return;
                returnResumes++;
                Check(clientSpecialPitScope != null && clientSpecialPitScope.player == player,
                    "actual PitRespawn return animation resumes within its own bound fall scope");
            };
            player.ImmuneToPits.onRead = delegate {
                sawScopedRead = clientSpecialPitScope != null;
                Check(!ReadClientSpecialPitImmunity(false, other), "special immunity cannot cover another player during native damage gate");
            };
            player.ExerciseFall(); player.DrainFixtureCoroutines();
            Check(sawScopedRead && returnResumes == 2 && player.healthHaver.damageCalls == 0 && clientSpecialPitScope == null,
                "native respawn retains scope after FallDownCR ends and restores it after every resume");
            other.ExerciseFall(); other.DrainFixtureCoroutines();
            Check(other.healthHaver.damageCalls == 1, "other player ordinary fall after special remains harmful");

            player = Fresh("client");
            player.LevelToLoadOnPitfall = "tt_sewer";
            player.ExerciseFall();
            GameManager.Instance.Dungeon.data = new DungeonData();
            player.DrainFixtureCoroutines();
            Check(player.healthHaver.damageCalls == 1 && clientSpecialPitScope == null,
                "fall scope cannot exempt native respawn after dungeon data changes");

            player = Fresh("client");
            player.LevelToLoadOnPitfall = "tt_sewer";
            player.ExerciseFall();
            Check(clientSpecialPitScope == null, "yielded actual fall has no globally active special immunity");
            foreach (IEnumerator routine in player.routines) ((IDisposable)routine).Dispose();
            player.routines.Clear(); player.SetAlreadyFalling(false);
            player.ExerciseFall(); player.DrainFixtureCoroutines();
            Check(player.healthHaver.damageCalls == 1 && clientSpecialPitScope == null,
                "disposed special coroutine does not exempt next ordinary fall");
        }

        public static bool FixtureBlockFall() { return false; }

        public static int Main(string[] arguments)
        {
            try
            {
                Fresh("host");
                Instance.InstallHiddenEntryFixture(new Harmony("etgm.1360.hidden.entry"));
                TestHell(); TestSecret(); TestFall(); TestSpecialReturn(); TestSpecialScope();
                HiddenFloorEntryNativeIlTests.Verify(arguments[0], Check);
                Console.WriteLine("HIDDEN_ENTRY checks=" + checks + " failures=0 boundary=EXTRACTED_NATIVE_METHODS_ENGINE_STANDINS");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message.StartsWith("FAIL ", StringComparison.Ordinal) ? error.Message : "INFRA " + error);
                return error.Message.StartsWith("FAIL ", StringComparison.Ordinal) ? 1 : 2;
            }
        }
    }
}
