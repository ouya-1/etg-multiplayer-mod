using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static GameManager FreshShortcut(bool client)
        {
            Fresh(client);
            GameManager manager = GameManager.Instance;
            manager.dungeonFloors.Clear();
            string[] scenes = { "tt_foyer", "tt_castle", "tt5", "tt_mines", "tt_catacombs", "tt_forge" };
            string[] prefabs = { "Base_Foyer", "Base_Castle", "Base_Gungeon", "Base_Mines", "Base_Catacombs", "Base_Forge" };
            for (int index = 0; index < scenes.Length; index++)
                manager.dungeonFloors.Add(new GameLevelDefinition { dungeonSceneName = scenes[index], dungeonPrefabPath = prefabs[index] });
            manager.customFloors.Add(new GameLevelDefinition { dungeonSceneName = "tt_bullethell", dungeonPrefabPath = "Base_BulletHell" });
            return manager;
        }

        private static FloorDescriptor ShortcutFloor(byte start, bool first, int generation)
        {
            FloorDescriptor floor = Floor(GameManager.Instance.dungeonFloors[start + 1].dungeonSceneName, 0, 0);
            floor.shortcutFloor = start; floor.firstShortcutFloor = first;
            floor.nextIndex = start + 2; floor.generation = generation;
            return floor;
        }

        private static void TestShortcutDescriptors()
        {
            for (byte start = 1; start <= 4; start++)
                foreach (bool first in new[] { false, true })
                foreach (bool rainbow in new[] { false, true })
                {
                    string label = start + "/" + first + "/rainbow=" + rainbow;
                    GameManager manager = FreshShortcut(false);
                    manager.CurrentGameMode = GameManager.GameMode.SHORTCUT;
                    manager.LastShortcutFloorLoaded = start; manager.IsLoadingFirstShortcutFloor = first;
                    manager.SetNextLevelIndex(start + 1); Instance.hostFloorCounter = 6;
                    FloorDescriptor floor = Instance.DescribeNativeDestination(null, true);
                    Check(floor != null && floor.shortcutFloor == start && floor.firstShortcutFloor == first
                        && floor.scene == manager.dungeonFloors[start + 1].dungeonSceneName && floor.nextIndex == start + 2
                        && floor.generation == 7, "describe target shortcut facts independently of network generation " + label);
                    GameStatsManager.Instance.rainbowRunToggled = rainbow;
                    Instance.BeginHostFloor(floor);
                    Check(Instance.currentFloorDescriptor.shortcutFloor == start
                        && Instance.currentFloorDescriptor.firstShortcutFloor == first && Instance.hostFloorCounter == 7
                        && Instance.currentFloorDescriptor.rainbow == rainbow,
                        "host commit captures rainbow and retains shortcut generation facts " + label);
                    byte[] packet = BuildFloorDescriptor(floor);
                    Check(packet.Length == 28 + floor.scene.Length && packet[6] == floor.scene.Length
                        && packet[7] == (byte)((start << 4) | (first ? 128 : 0)) && packet[27] == 0
                        && packet[24] == (rainbow ? 2 : 0)
                        && BitConverter.ToInt32(packet, 12) == 7 && BitConverter.ToInt32(packet, 20) == start + 2,
                        "shortcut wire preserves header28 and independent flags " + label);

                    manager = FreshShortcut(true);
                    manager.CurrentGameMode = GameManager.GameMode.BOSSRUSH;
                    manager.LastShortcutFloorLoaded = 4; manager.IsLoadingFirstShortcutFloor = !first;
                    manager.consumeShortcutFirst = true;
                    GameStatsManager.Instance.rainbowRunToggled = !rainbow;
                    GameManager.IsCoopPast = GameManager.IsGunslingerPast = true;
                    Instance.checkNativeRoute = true;
                    Instance.AcceptFloorDescriptor(packet);
                    Check(Instance.currentFloorDescriptor != null && Instance.currentFloorDescriptor.shortcutFloor == start
                        && Instance.currentFloorDescriptor.firstShortcutFloor == first && Instance.myFloor == 7
                        && Instance.currentFloorDescriptor.rainbow == rainbow && !Instance.currentFloorDescriptor.restart
                        && GameStatsManager.Instance.rainbowRunToggled == !rainbow
                        && manager.loads == 0 && manager.CurrentGameMode == GameManager.GameMode.BOSSRUSH,
                        "shortcut admission defers native loading " + label);
                    Instance.TickExplicitFloor(0.1f);
                    Check(manager.loads == 1 && manager.loadedScene == floor.scene && manager.loadedMode == GameManager.GameMode.SHORTCUT
                        && manager.loadedShortcutFloor == start && manager.loadedFirstShortcutFloor == first
                        && manager.loadedRainbow == rainbow && GameStatsManager.Instance.rainbowRunToggled == !rainbow
                        && !manager.loadedCoop && !manager.loadedGunslinger && Instance.clientArkReset == 0,
                        "Tick loads shortcut mode start and first before native call " + label);
                    Instance.nativeReady = true;
                    Instance.TickExplicitFloor(0.1f);
                    Check(!manager.IsLoadingFirstShortcutFloor && Instance.lastFollowedFloor == 7
                        && Instance.clientLoadingFloor == null && Instance.readySends == 1,
                        "native consumption of first does not block ready " + label);
                    Instance.AcceptFloorDescriptor(packet); Instance.TickExplicitFloor(0.1f);
                    Check(manager.loads == 1 && !manager.IsLoadingFirstShortcutFloor,
                        "duplicate shortcut descriptor never replays first generation " + label);
                }

            for (byte start = 1; start <= 4; start++)
                foreach (byte reset in new byte[] { 1, 2 })
                {
                    FreshShortcut(true);
                    FloorDescriptor floor = Floor(reset == 1 ? "fs_coop" : "tt_bullethell", reset == 1 ? (byte)1 : (byte)3, reset);
                    floor.nextIndex = 6; floor.shortcutFloor = start; floor.firstShortcutFloor = true;
                    byte[] packet = BuildFloorDescriptor(floor);
                    Instance.AcceptFloorDescriptor(packet);
                    FloorDescriptor accepted = Instance.currentFloorDescriptor;
                    Check(packet[7] == (byte)(floor.pastMode | (reset << 2) | (start << 4) | 128)
                        && accepted != null && accepted.pastMode == floor.pastMode && accepted.arkReset == reset
                        && accepted.shortcutFloor == start && accepted.firstShortcutFloor && accepted.bossRushMode == 0,
                        "shortcut high bits preserve Past mode and Ark reset " + start + "/" + reset);
                    InvokeNativeFloorDestination(accepted);
                    Check(GameManager.Instance.loadedCoop && GameManager.Instance.loadedGunslinger == (reset == 2)
                        && GameManager.Instance.loadedShortcutFloor == start,
                        "mixed flags reach independent native Past and shortcut state " + start + "/" + reset);
                }
        }

        private static void TestShortcutProgression()
        {
            for (byte start = 1; start <= 4; start++)
            {
                GameManager manager = FreshShortcut(false);
                manager.CurrentGameMode = GameManager.GameMode.SHORTCUT;
                manager.LastShortcutFloorLoaded = start; manager.IsLoadingFirstShortcutFloor = false;
                Instance.hostFloorCounter = 7;
                manager.SetNextLevelIndex(start + 2);
                string target = start == 4 ? "tt_bullethell" : manager.dungeonFloors[start + 2].dungeonSceneName;
                FloorDescriptor floor = Instance.DescribeNativeDestination(start == 4 ? target : null, start != 4);
                Check(floor != null && floor.shortcutFloor == start && !floor.firstShortcutFloor
                    && floor.scene == target && floor.nextIndex == Math.Min(start + 3, manager.dungeonFloors.Count)
                    && !floor.restart && floor.cloneSlot == 0 && floor.generation == 8,
                    "later floor retains shortcut start without first replay " + start);
                byte[] packet = BuildFloorDescriptor(floor);
                manager = FreshShortcut(true);
                manager.IsLoadingFirstShortcutFloor = true;
                Instance.AcceptFloorDescriptor(packet); Instance.TickExplicitFloor(0.1f);
                Check(manager.loads == 1 && manager.loadedScene == target
                    && manager.loadedMode == GameManager.GameMode.SHORTCUT && manager.loadedShortcutFloor == start
                    && !manager.loadedFirstShortcutFloor, "later floor loader suppresses first " + start);

                foreach (bool first in new[] { false, true })
                {
                    manager = FreshShortcut(true);
                    floor = ShortcutFloor(start, first, 1);
                    manager.IsLoadingFirstShortcutFloor = !first;
                    Instance.AcceptFloorDescriptor(BuildFloorDescriptor(floor)); Instance.TickExplicitFloor(0.1f);
                    Check(manager.loads == 1 && manager.loadedShortcutFloor == start && manager.loadedFirstShortcutFloor == first
                        && Instance.currentFloorDescriptor.generation == 1 && !Instance.currentFloorDescriptor.restart,
                        "generation one codec obeys target first fact independently " + start + "/" + first);
                }
            }

            GameManager normal = FreshShortcut(false);
            normal.LastShortcutFloorLoaded = 4; normal.IsLoadingFirstShortcutFloor = true;
            FloorDescriptor ordinary = Instance.DescribeNativeDestination("tt_castle", false);
            Check(ordinary.shortcutFloor == 0 && !ordinary.firstShortcutFloor,
                "normal description ignores stale native shortcut fields");
            byte[] normalPacket = BuildFloorDescriptor(ordinary);
            normal = FreshShortcut(true); normal.CurrentGameMode = GameManager.GameMode.SHORTCUT;
            normal.LastShortcutFloorLoaded = 4; normal.IsLoadingFirstShortcutFloor = true;
            Instance.AcceptFloorDescriptor(normalPacket); Instance.TickExplicitFloor(0.1f);
            Check(normal.loads == 1 && normal.loadedMode == GameManager.GameMode.NORMAL
                && normal.loadedShortcutFloor == 0 && !normal.loadedFirstShortcutFloor,
                "ordinary loader clears all stale shortcut state before native call");

            foreach (byte mode in new byte[] { BossRushRoutes.Normal, BossRushRoutes.Super })
            {
                GameManager manager = FreshShortcut(true);
                manager.CurrentGameMode = GameManager.GameMode.SHORTCUT;
                manager.LastShortcutFloorLoaded = 4; manager.IsLoadingFirstShortcutFloor = true;
                FloorDescriptor rush = Floor("tt_castle", 0, 0); rush.nextIndex = 2; rush.bossRushMode = mode;
                Instance.AcceptFloorDescriptor(BuildFloorDescriptor(rush)); Instance.TickExplicitFloor(0.1f);
                Check(Instance.currentFloorDescriptor != null && Instance.currentFloorDescriptor.bossRushMode == mode
                    && Instance.currentFloorDescriptor.shortcutFloor == 0 && !Instance.currentFloorDescriptor.firstShortcutFloor
                    && manager.loads == 1 && (byte)manager.loadedMode == mode
                    && manager.loadedShortcutFloor == 0 && !manager.loadedFirstShortcutFloor,
                    "Rush route and loader remain independent of stale shortcut state " + mode);
            }
        }

        private static void TestShortcutClone()
        {
            for (byte start = 1; start <= 4; start++)
            {
                GameManager manager = FreshShortcut(false);
                manager.CurrentGameMode = GameManager.GameMode.SHORTCUT;
                manager.LastShortcutFloorLoaded = start; manager.IsLoadingFirstShortcutFloor = false;
                manager.SetNextLevelIndex(6);
                Instance.hostFloorCounter = 7; Instance.teamCloneSlot = 1;
                CloneSetNextLevelIndex(manager, 1 + manager.LastShortcutFloorLoaded);
                CloneDelayedNextLevel(manager, 0.5f);
                FloorDescriptor floor = Instance.capturedCloneFloor;
                Check(Instance.cloneCheckpointCalls == 1 && Instance.capturedCloneNext && Instance.capturedCloneCustom == null
                    && floor != null && floor.scene == manager.dungeonFloors[start + 1].dungeonSceneName
                    && floor.nextIndex == start + 2 && floor.shortcutFloor == start && !floor.firstShortcutFloor
                    && floor.epoch == Instance.sessionEpoch && floor.generation == 8 && !floor.restart && floor.cloneSlot == 1,
                    "real Clone wrappers capture same-epoch next generation at shortcut origin " + start);
                Check(manager.delayedNextLoads == 1 && manager.delayedRushLoads == 0
                    && manager.delayedNextIndex == start + 1 && manager.delayedNextDelay == 0.5f && manager.loads == 0,
                    "real Clone wrappers schedule native next load using one plus shortcut start " + start);
                Instance.holdCloneCheckpoint = true;
                CloneDelayedNextLevel(manager, 0.5f);
                Check(Instance.cloneCheckpointCalls == 2 && manager.delayedNextLoads == 1,
                    "Clone checkpoint barrier defers native load " + start);
                Instance.BeginHostFloor(floor);
                Check(Instance.hostFloorCounter == 8 && Instance.currentFloorDescriptor.epoch == 42
                    && !Instance.currentFloorDescriptor.restart && Instance.currentFloorDescriptor.cloneSlot == 1,
                    "Clone host commit increments generation without restarting session " + start);
                byte[] packet = BuildFloorDescriptor(floor);

                manager = FreshShortcut(true);
                manager.CurrentGameMode = GameManager.GameMode.SHORTCUT;
                manager.LastShortcutFloorLoaded = start; manager.SetNextLevelIndex(6);
                Instance.myFloor = 7; Instance.lastFollowedFloor = 7;
                Instance.AcceptFloorDescriptor(packet);
                Check(Instance.sessionEpoch == 42 && Instance.myFloor == 8 && Instance.currentFloorDescriptor != null
                    && Instance.currentFloorDescriptor.cloneSlot == 1 && !Instance.currentFloorDescriptor.restart,
                    "client admits Clone as same-epoch next floor " + start);
                CloneSetNextLevelIndex(manager, 1 + manager.LastShortcutFloorLoaded);
                CloneDelayedNextLevel(manager, 0.5f);
                Check((int)NativeNextFloor.GetValue(manager) == 6 && manager.delayedNextLoads == 0
                    && manager.delayedRushLoads == 0 && Instance.cloneCheckpointCalls == 0,
                    "client Clone wrappers leave native destination to authoritative follow " + start);
                manager.IsLoadingFirstShortcutFloor = true;
                Instance.TickExplicitFloor(0.1f);
                Check(manager.loads == 1 && manager.loadedScene == floor.scene && manager.loadedShortcutFloor == start
                    && manager.loadedMode == GameManager.GameMode.SHORTCUT && !manager.loadedFirstShortcutFloor
                    && (int)NativeNextFloor.GetValue(manager) == start + 2,
                    "client Clone follow returns to shortcut origin without first replay " + start);
            }
        }

        private static void TestShortcutReadiness()
        {
            foreach (bool shortcut in new[] { false, true })
            {
                GameManager manager = FreshShortcut(true);
                FloorDescriptor floor = ShortcutFloor(2, shortcut, 7);
                if (!shortcut) floor.shortcutFloor = 0;
                Instance.checkNativeRoute = true;
                Instance.AcceptFloorDescriptor(BuildFloorDescriptor(floor)); Instance.TickExplicitFloor(0.1f);
                Instance.nativeReady = true;
                manager.CurrentGameMode = shortcut ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT;
                manager.LastShortcutFloorLoaded = 2;
                Instance.TickExplicitFloor(0.1f);
                Check(Instance.readySends == 0 && Instance.clientLoadingFloor != null && Instance.lastFollowedFloor == 0,
                    "same scene and cursor with wrong NORMAL SHORTCUT mode cannot send ready " + shortcut);
                manager.CurrentGameMode = shortcut ? GameManager.GameMode.SHORTCUT : GameManager.GameMode.NORMAL;
                if (shortcut)
                {
                    manager.LastShortcutFloorLoaded = 3;
                    Instance.TickExplicitFloor(0.1f);
                    Check(Instance.readySends == 0 && Instance.clientLoadingFloor != null,
                        "same shortcut scene and mode with wrong start cannot send ready");
                    manager.LastShortcutFloorLoaded = 2;
                }
                manager.IsLoadingFirstShortcutFloor = false;
                Instance.TickExplicitFloor(0.1f);
                Check(Instance.readySends == 1 && Instance.lastFollowedFloor == 7 && manager.loads == 1,
                    "matching persistent route sends ready despite consumed first bit " + shortcut);
            }
        }

        private static void TestInvalidShortcutFlags()
        {
            foreach (byte flags in new byte[] { 0x50, 0x60, 0x70, 0x80, 0x8A, 0x1C, 0x10, 0x90 })
            {
                GameManager manager = FreshShortcut(true);
                FloorDescriptor prior = Floor("tt_bullethell", 2, 2); prior.nextIndex = 6;
                Instance.AcceptFloorDescriptor(BuildFloorDescriptor(prior));
                FloorDescriptor admitted = Instance.currentFloorDescriptor;
                int clears = Instance.enemyClears, prepared = Instance.prepares;
                manager.CurrentGameMode = GameManager.GameMode.SHORTCUT;
                manager.LastShortcutFloorLoaded = 4; manager.IsLoadingFirstShortcutFloor = true;
                GameManager.IsCoopPast = GameManager.IsGunslingerPast = true;
                FloorDescriptor invalid = Floor("tt_castle", 0, 0); invalid.generation = 3; invalid.nextIndex = 2;
                if (flags == 0x10 || flags == 0x90)
                { invalid.bossRushMode = flags == 0x10 ? BossRushRoutes.Normal : BossRushRoutes.Super; invalid.nextIndex = 2; }
                byte[] packet = BuildFloorDescriptor(invalid); packet[7] = flags;
                Instance.AcceptFloorDescriptor(packet);
                Check(ReferenceEquals(Instance.currentFloorDescriptor, admitted) && Instance.myFloor == 2
                    && Instance.currentFloorDescriptor.pastMode == 2 && Instance.currentFloorDescriptor.bossRushMode == 0
                    && Instance.clientArkReset == 2 && Instance.enemyClears == clears && Instance.prepares == prepared
                    && manager.loads == 0 && manager.CurrentGameMode == GameManager.GameMode.SHORTCUT
                    && manager.LastShortcutFloorLoaded == 4 && manager.IsLoadingFirstShortcutFloor
                    && GameManager.IsCoopPast && GameManager.IsGunslingerPast,
                    "invalid shortcut flags preserve admitted Past action and native state " + flags);
                FloorDescriptor valid = ShortcutFloor(3, true, 3);
                Instance.AcceptFloorDescriptor(BuildFloorDescriptor(valid)); Instance.TickExplicitFloor(0.1f);
                Check(Instance.myFloor == 3 && manager.loads == 1 && manager.loadedShortcutFloor == 3
                    && manager.loadedFirstShortcutFloor && !manager.loadedCoop && !manager.loadedGunslinger
                    && manager.PrimaryPlayer.inventory.destroys == 0,
                    "invalid packet does not poison next valid route or replay old Ark action " + flags);
            }
        }

        private static void TestShortcutCheckpoints()
        {
            for (byte start = 1; start <= 4; start++)
                foreach (bool first in new[] { false, true })
                {
                    string label = start + "/" + first;
                    GameManager manager = FreshShortcut(false);
                    FloorDescriptor floor = ShortcutFloor(start, first, 7);
                    floor.rainbow = true;
                    HostCheckpoint checkpoint = Checkpoint(floor);
                    checkpoint.native.mode = first ? (byte)GameManager.GameMode.NORMAL : (byte)GameManager.GameMode.SHORTCUT;
                    checkpoint.native.shortcut = first ? 0 : start % 4 + 1;
                    byte[] packed = PackRecoveryFile(1, EncodeHostCheckpoint(checkpoint));
                    HostCheckpoint decoded = DecodeHostCheckpoint(UnpackRecoveryFile(1, packed));
                    Check(BitConverter.ToUInt16(packed, 4) == 14 && decoded != null && decoded.floor.generation == 7
                        && decoded.floor.shortcutFloor == start && decoded.floor.firstShortcutFloor == first
                        && decoded.floor.scene == floor.scene && decoded.floor.nextIndex == floor.nextIndex
                        && decoded.floor.rainbow && decoded.native.rainbow
                        && decoded.native.value == 71 && decoded.native.mode == checkpoint.native.mode
                        && decoded.native.shortcut == checkpoint.native.shortcut && decoded.players.Count == 2
                        && decoded.players[1].identity == Instance.participantId,
                        "host14 roundtrip separates target shortcut facts from previous native context " + label);
                    manager.IsLoadingFirstShortcutFloor = !first; manager.consumeShortcutFirst = true;
                    Instance.ApplyCheckpointNativeContext(decoded.native);
                    Check((byte)manager.CurrentGameMode == checkpoint.native.mode
                        && manager.LastShortcutFloorLoaded == checkpoint.native.shortcut && GameStatsManager.Instance.rainbowRunToggled,
                        "real host native context apply installs previous mode start and rainbow " + label);
                    manager.SetNextLevelIndex(decoded.floor.nextIndex);
                    InvokeNativeFloorDestination(decoded.floor);
                    Check(manager.loadedMode == GameManager.GameMode.SHORTCUT && manager.loadedShortcutFloor == start
                        && manager.loadedFirstShortcutFloor == first && !manager.IsLoadingFirstShortcutFloor
                        && manager.loadedRainbow
                        && NativeFloorDestinationMatches(decoded.floor, manager, manager.GetLevelDefinitionFromName(floor.scene)),
                        "checkpoint loader overrides previous native context with target first facts " + label);

                    manager = FreshShortcut(true);
                    floor = ShortcutFloor(start, first, 7); floor.resume = true; floor.rainbow = true;
                    Instance.AcceptFloorDescriptor(BuildFloorDescriptor(floor));
                    checkpoint = Checkpoint(floor); DeliverCheckpoint(checkpoint);
                    Check(Instance.clientHostResumeRequired && Instance.clientHostCheckpoint != null && Instance.recoveryErrors == 0,
                        "restore header accepts matching shortcut target " + label);
                    Instance.ApplyCheckpointNativeContext(Instance.clientHostCheckpoint.native);
                    Check(Instance.clientHostCheckpoint.floor.rainbow && !GameStatsManager.Instance.rainbowRunToggled
                        && ReadNpcRainbowMode(GameStatsManager.Instance.rainbowRunToggled),
                        "client restore retains personal toggle while shortcut descriptor supplies rainbow " + label);
                    checkpoint.floor.shortcutFloor = (byte)(start % 4 + 1); DeliverCheckpoint(checkpoint);
                    Check(Instance.clientHostCheckpoint == null && Instance.recoveryErrors == 1,
                        "restore header rejects different start on same scene " + label);
                    checkpoint.floor.shortcutFloor = start; checkpoint.floor.firstShortcutFloor = !first;
                    DeliverCheckpoint(checkpoint);
                    Check(Instance.clientHostCheckpoint == null && Instance.recoveryErrors == 2,
                        "restore header rejects different target first fact " + label);
                    checkpoint.floor.firstShortcutFloor = first; DeliverCheckpoint(checkpoint);
                    manager.IsLoadingFirstShortcutFloor = !first;
                    Instance.TickExplicitFloor(0.1f);
                    Check(Instance.clientHostCheckpoint != null && manager.loads == 1
                        && manager.loadedShortcutFloor == start && manager.loadedFirstShortcutFloor == first
                        && manager.loadedRainbow && !GameStatsManager.Instance.rainbowRunToggled
                        && Instance.currentFloorDescriptor.generation == 7 && Instance.clientArkReset == 0,
                        "resumed generation seven rebuild uses stored target first fact " + label);
                }

            FreshShortcut(true);
            FloorDescriptor validFloor = ShortcutFloor(1, true, 7);
            HostCheckpoint validCheckpoint = Checkpoint(validFloor);
            int shortcutOffset = 102 + validFloor.scene.Length;
            foreach (byte invalidStart in new byte[] { 0, 5, 6, 7 })
            {
                byte[] payload = EncodeHostCheckpoint(validCheckpoint); payload[shortcutOffset] = invalidStart;
                Check(DecodeHostCheckpoint(payload) == null, "checkpoint decoder rejects invalid shortcut start " + invalidStart);
                HostCheckpoint invalid = Checkpoint(ShortcutFloor(1, true, 7)); invalid.floor.shortcutFloor = invalidStart;
                Check(Rejects(delegate { EncodeHostCheckpoint(invalid); }),
                    "checkpoint encoder rejects invalid shortcut start " + invalidStart);
            }
            byte[] invalidBoolean = EncodeHostCheckpoint(validCheckpoint); invalidBoolean[shortcutOffset + 1] = 2;
            Check(DecodeHostCheckpoint(invalidBoolean) == null, "checkpoint decoder rejects nonboolean first flag");
            foreach (byte mode in new byte[] { BossRushRoutes.Normal, BossRushRoutes.Super })
            {
                FloorDescriptor rush = Floor("tt_castle", 0, 0); rush.nextIndex = 2; rush.bossRushMode = mode;
                HostCheckpoint checkpoint = Checkpoint(rush);
                byte[] payload = EncodeHostCheckpoint(checkpoint); payload[102 + rush.scene.Length] = 1;
                Check(DecodeHostCheckpoint(payload) == null, "checkpoint decoder rejects Rush shortcut conflict " + mode);
                checkpoint.floor.shortcutFloor = 1;
                Check(Rejects(delegate { EncodeHostCheckpoint(checkpoint); }), "checkpoint encoder rejects Rush shortcut conflict " + mode);
            }
        }

        private static void TestShortcutRoutes()
        {
            TestShortcutDescriptors(); TestShortcutProgression(); TestShortcutClone(); TestShortcutReadiness();
            TestInvalidShortcutFlags(); TestShortcutCheckpoints();
        }
    }
}
