using System;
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
                    bool ordinaryPit = string.IsNullOrEmpty(expected);
                    Check(player.healthHaver.damageCalls == (ordinaryPit ? 1 : 0)
                        && player.fixturePitReturns == (ordinaryPit ? 1 : 0)
                        && player.healthHaver.health == (ordinaryPit ? 5.5f : 6f)
                        && GameManager.Instance.customLoads == (!ordinaryPit && expected != "midgamesave" ? 1 : 0)
                        && (ordinaryPit || expected == "midgamesave" || GameManager.Instance.loadedScene == expected)
                        && player.CurrentInputState == PlayerInputState.AllInput && !player.IsFalling,
                        "fixture fall completion consumes actual native cache and preserves ordinary damage return " + role + "/" + destination);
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
                        && (role == "client" ? player.fixturePitReturns == 1 : GameManager.Instance.loadedScene == "tt_nakatomi"),
                        "Nakatomi route respects authority after fixture completion " + role + "/" + shop);
                }

            foreach (string role in new[] { "client", "host", "offline", "absent" })
            {
                PlayerController player = Fresh(role);
                RoomHandler source = player.CurrentRoom, target = new RoomHandler();
                int transfers = 0; source.TargetPitfallRoom = target; source.OnTargetPitfallRoom = delegate { transfers++; };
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

        public static bool FixtureBlockFall() { return false; }

        public static int Main()
        {
            try
            {
                Fresh("host");
                Instance.InstallHiddenEntryFixture(new Harmony("etgm.1043.hidden.entry"));
                TestHell(); TestSecret(); TestFall();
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
