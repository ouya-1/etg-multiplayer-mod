using System;
using System.IO;
using System.Text.RegularExpressions;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public float sqrMagnitude
        {
            get { return x * x + y * y; }
        }

        public static Vector2 operator -(Vector2 a, Vector2 b)
        {
            return new Vector2(a.x - b.x, a.y - b.y);
        }
    }

    public static class Mathf
    {
        public static int FloorToInt(float value)
        {
            return (int)Math.Floor(value);
        }
    }
}

namespace Dungeonator
{
    public enum CellType
    {
        WALL = 1,
        FLOOR = 2,
        PIT = 4
    }

    public struct IntVector2
    {
        public int x;
        public int y;

        public IntVector2(int x, int y)
        {
            this.x = x;
            this.y = y;
        }
    }

    public sealed class CellArea
    {
        public IntVector2 basePosition;
        public IntVector2 dimensions;
    }

    public sealed class RoomHandler
    {
        public CellArea area;
    }

    public sealed class CellData
    {
        public CellType type;
        public bool isOccupied;
        public bool containsTrap;
        public bool isExitCell;
        public RoomHandler parentRoom;
    }

    public sealed class DungeonData
    {
        private readonly CellData[,] cells;
        private readonly int width;
        private readonly int height;

        public DungeonData(int width, int height)
        {
            this.width = width;
            this.height = height;
            cells = new CellData[width, height];
        }

        public void SetCell(int x, int y, CellData cell)
        {
            cells[x, y] = cell;
        }

        public bool CheckInBoundsAndValid(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return false;
            return cells[x, y] != null;
        }

        public CellData this[int x, int y]
        {
            get { return cells[x, y]; }
        }
    }

    public sealed class Dungeon
    {
        public DungeonData data;
    }
}

public sealed class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public Dungeon Dungeon;
}

public class dfAtlas
{
    public string Name;

    public dfAtlas(string name)
    {
        Name = name;
    }
}

public class dfFontBase
{
    public string Name;

    public dfFontBase(string name)
    {
        Name = name;
    }
}

public sealed class dfFont : dfFontBase
{
    public dfAtlas Atlas;

    public dfFont(string name, dfAtlas atlas) : base(name)
    {
        Atlas = atlas;
    }
}

public sealed class dfLabel
{
    public dfFontBase Font;
    public dfAtlas Atlas;
}

public static class ThreePlayerBatch3Tests
{
    private static int passed;
    private static int failed;

    public static int Main(string[] args)
    {
        string sourceDir = args != null && args.Length > 0 ? args[0] : "";

        Run("label_font_syncs_bitmap_atlas", TestLabelFontSyncsBitmapAtlas);
        Run("label_font_non_bitmap_preserves_atlas", TestLabelFontNonBitmapPreservesAtlas);
        Run("label_font_null_safe", TestLabelFontNullSafe);

        Run("drop_valid_floor_preserved", TestDropValidFloorPreserved);
        Run("drop_wall_relocates_to_nearest_floor", TestDropWallRelocatesToNearestFloor);
        Run("drop_pit_and_covered_pit_relocate_to_nearest_floor", TestDropPitAndCoveredPitRelocate);
        Run("drop_out_of_bounds_relocates_to_nearest_floor", TestDropOutOfBoundsRelocates);
        Run("drop_occupied_trap_exit_other_room_relocate_unrecorded", TestDropBlockedFloorRelocatesUnrecorded);
        Run("drop_recorded_floor_preserved_even_if_occupied", TestDropRecordedFloorPreserved);
        Run("drop_no_valid_floor_falls_back_false", TestDropNoValidFloorFallsBackFalse);
        Run("punchout_reward_angle_spread_bounded", TestPunchoutRewardAngleSpreadBounded);

        if (!string.IsNullOrEmpty(sourceDir))
        {
            Run("punchout_hud_no_default_font_override", delegate { TestPunchoutHudNoDefaultFontOverride(sourceDir); });
            Run("menu_and_pause_use_label_font_apply", delegate { TestMenuAndPauseUseLabelFontApply(sourceDir); });
            Run("punchout_loot_uses_ground_drop_and_retries", delegate { TestPunchoutLootContract(sourceDir); });
            Run("midrun_catchup_resolves_all_four_categories", delegate { TestMidRunCatchUpContract(sourceDir); });
            Run("ox_drop_host_only_and_uses_ground_drop", delegate { TestOxDropContract(sourceDir); });
            Run("gunsling_recovery_uses_ground_drop", delegate { TestGunslingRecoveryContract(sourceDir); });
            Run("csharp5_syntax_check", delegate { TestCSharp5SyntaxContract(sourceDir); });
        }

        Console.WriteLine("SUMMARY passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine("FAIL " + name + ": " + ex.Message);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void AssertApprox(float actual, float expected, string message)
    {
        if (Math.Abs(actual - expected) > 0.001f)
            throw new Exception(message + " expected=" + expected + " actual=" + actual);
    }

    private static RoomHandler BuildTestDungeon(out DungeonData data)
    {
        RoomHandler room = new RoomHandler();
        room.area = new CellArea
        {
            basePosition = new IntVector2(2, 2),
            dimensions = new IntVector2(6, 6)
        };
        data = new DungeonData(12, 12);
        for (int x = 0; x < 12; x++)
        {
            for (int y = 0; y < 12; y++)
            {
                bool inside = x >= 2 && x < 8 && y >= 2 && y < 8;
                data.SetCell(x, y, new CellData
                {
                    type = inside ? CellType.FLOOR : CellType.WALL,
                    parentRoom = inside ? room : null
                });
            }
        }
        GameManager.HasInstance = true;
        GameManager.Instance = new GameManager { Dungeon = new Dungeon { data = data } };
        return room;
    }

    private static void TestLabelFontSyncsBitmapAtlas()
    {
        dfAtlas englishAtlas = new dfAtlas("EnglishAtlas");
        dfAtlas chineseAtlas = new dfAtlas("ChineseAtlas");
        dfFont chineseFont = new dfFont("ChineseBitmapFont", chineseAtlas);
        dfLabel label = new dfLabel { Font = new dfFont("EnglishFont", englishAtlas), Atlas = englishAtlas };

        LabelFont.Apply(label, chineseFont);
        Assert(ReferenceEquals(label.Font, chineseFont), "Font was not updated to chineseFont.");
        Assert(ReferenceEquals(label.Atlas, chineseAtlas), "Atlas was not synced to chineseFont.Atlas.");
    }

    private static void TestLabelFontNonBitmapPreservesAtlas()
    {
        dfAtlas existingAtlas = new dfAtlas("ExistingAtlas");
        dfFontBase dynamicFont = new dfFontBase("DynamicFont");
        dfLabel label = new dfLabel { Atlas = existingAtlas };

        LabelFont.Apply(label, dynamicFont);
        Assert(ReferenceEquals(label.Font, dynamicFont), "Font was not updated to dynamicFont.");
        Assert(ReferenceEquals(label.Atlas, existingAtlas), "Atlas should remain untouched for non-bitmap dfFontBase.");
    }

    private static void TestLabelFontNullSafe()
    {
        dfAtlas existingAtlas = new dfAtlas("ExistingAtlas");
        dfFont existingFont = new dfFont("ExistingFont", existingAtlas);
        dfLabel label = new dfLabel { Font = existingFont, Atlas = existingAtlas };

        LabelFont.Apply(null, existingFont);
        LabelFont.Apply(label, null);
        Assert(ReferenceEquals(label.Font, existingFont), "Null font should not clear existing Font.");
        Assert(ReferenceEquals(label.Atlas, existingAtlas), "Null font should not clear existing Atlas.");
    }

    private static void TestDropValidFloorPreserved()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        Vector2 requested = new Vector2(4.25f, 5.75f);
        Vector2 resolved;

        bool ok = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(ok, "Valid FLOOR cell should resolve true.");
        AssertApprox(resolved.x, requested.x, "Valid FLOOR x should be preserved.");
        AssertApprox(resolved.y, requested.y, "Valid FLOOR y should be preserved.");
    }

    private static void TestDropWallRelocatesToNearestFloor()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        data[2, 2].type = CellType.WALL;
        data[2, 3].type = CellType.WALL;
        data[3, 2].type = CellType.WALL;
        Vector2 requested = new Vector2(1.4f, 2.3f);
        Vector2 resolved;

        bool ok = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(ok, "WALL drop should relocate to nearest FLOOR.");
        int cx = Mathf.FloorToInt(resolved.x);
        int cy = Mathf.FloorToInt(resolved.y);
        Assert(data[cx, cy].type == CellType.FLOOR, "Relocated cell must be CellType.FLOOR.");
        AssertApprox(resolved.x, 3.5f, "Nearest floor x");
        AssertApprox(resolved.y, 3.5f, "Nearest floor y");
    }

    private static void TestDropPitAndCoveredPitRelocate()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        // Simulate a pit (including a covered pit: CellType.PIT with isOccupied=false)
        data[4, 4].type = CellType.PIT;
        data[4, 4].isOccupied = false;
        data[4, 4].containsTrap = false;
        Vector2 requested = new Vector2(4.5f, 4.5f);

        Vector2 unrecordedResolved;
        bool okUnrecorded = GroundDropPosition.TryResolve(room, requested, false, out unrecordedResolved);
        Assert(okUnrecorded, "Unrecorded PIT drop should relocate.");
        int ux = Mathf.FloorToInt(unrecordedResolved.x);
        int uy = Mathf.FloorToInt(unrecordedResolved.y);
        Assert(data[ux, uy].type == CellType.FLOOR, "Unrecorded PIT drop must land on FLOOR, not PIT.");
        Assert(!(ux == 4 && uy == 4), "Unrecorded PIT drop must move off (4,4).");

        Vector2 recordedResolved;
        bool okRecorded = GroundDropPosition.TryResolve(room, requested, true, out recordedResolved);
        Assert(okRecorded, "Recorded PIT drop (Ox/Gunsling) should relocate.");
        int rx = Mathf.FloorToInt(recordedResolved.x);
        int ry = Mathf.FloorToInt(recordedResolved.y);
        Assert(data[rx, ry].type == CellType.FLOOR, "Recorded PIT drop must land on real FLOOR, not covered PIT.");
        Assert(!(rx == 4 && ry == 4), "Recorded PIT drop must move off (4,4).");

        // Also ensure PIT is never selected during room scan even if it is closer than any FLOOR.
        for (int x = 2; x < 8; x++)
            for (int y = 2; y < 8; y++)
                data[x, y].type = CellType.PIT;
        data[7, 7].type = CellType.FLOOR;

        Vector2 scanResolved;
        bool okScan = GroundDropPosition.TryResolve(room, new Vector2(2.5f, 2.5f), false, out scanResolved);
        Assert(okScan, "Room with single FLOOR among PITs should find that FLOOR.");
        AssertApprox(scanResolved.x, 7.5f, "Scan must skip PIT cells and pick (7,7) x");
        AssertApprox(scanResolved.y, 7.5f, "Scan must skip PIT cells and pick (7,7) y");
    }

    private static void TestDropOutOfBoundsRelocates()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        Vector2 requested = new Vector2(-5.0f, 3.2f);
        Vector2 resolved;

        bool ok = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(ok, "Out-of-bounds drop should relocate into room FLOOR.");
        AssertApprox(resolved.x, 2.5f, "Nearest in-room floor x");
        AssertApprox(resolved.y, 3.5f, "Nearest in-room floor y");
    }

    private static void TestDropBlockedFloorRelocatesUnrecorded()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        RoomHandler otherRoom = new RoomHandler();

        data[4, 4].isOccupied = true;
        data[4, 5].containsTrap = true;
        data[5, 4].isExitCell = true;
        data[3, 4].parentRoom = otherRoom;

        Vector2 resolved;
        Assert(GroundDropPosition.TryResolve(room, new Vector2(4.5f, 4.5f), false, out resolved), "Occupied floor should relocate.");
        int cx = Mathf.FloorToInt(resolved.x);
        int cy = Mathf.FloorToInt(resolved.y);
        Assert(!data[cx, cy].isOccupied && !data[cx, cy].containsTrap && !data[cx, cy].isExitCell && data[cx, cy].parentRoom == room,
            "Relocated unrecorded cell must be clean FLOOR in target room.");
        AssertApprox(resolved.x, 4.5f, "Expected (4,3) x");
        AssertApprox(resolved.y, 3.5f, "Expected (4,3) y");
    }

    private static void TestDropRecordedFloorPreserved()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        data[5, 5].isOccupied = true;
        data[5, 5].containsTrap = true;
        Vector2 requested = new Vector2(5.2f, 5.8f);
        Vector2 resolved;

        bool ok = GroundDropPosition.TryResolve(room, requested, true, out resolved);
        Assert(ok, "Recorded FLOOR position should stay valid even if occupied/trap.");
        AssertApprox(resolved.x, requested.x, "Recorded FLOOR x preserved");
        AssertApprox(resolved.y, requested.y, "Recorded FLOOR y preserved");
    }

    private static void TestDropNoValidFloorFallsBackFalse()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        for (int x = 2; x < 8; x++)
            for (int y = 2; y < 8; y++)
                data[x, y].type = (x + y) % 2 == 0 ? CellType.WALL : CellType.PIT;

        Vector2 requested = new Vector2(4.1f, 4.9f);
        Vector2 resolved;
        bool ok = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(!ok, "Room with no valid FLOOR must return false.");
        AssertApprox(resolved.x, requested.x, "Fallback x must equal requested.");
        AssertApprox(resolved.y, requested.y, "Fallback y must equal requested.");

        bool okNullRoom = GroundDropPosition.TryResolve(null, new Vector2(0.5f, 0.5f), false, out resolved);
        Assert(!okNullRoom, "Null room with WALL cell must return false.");

        GameManager.Instance = null;
        bool okNoDungeon = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(!okNoDungeon, "Missing GameManager/Dungeon must return false.");
    }

    private static void TestPunchoutRewardAngleSpreadBounded()
    {
        for (int rewardCount = 1; rewardCount <= 8; rewardCount++)
        {
            for (int index = 0; index < rewardCount; index++)
            {
                int sideCount = (rewardCount + (index % 2 == 0 ? 1 : 0)) / 2;
                double spread = sideCount <= 1 ? 0.0 : -Math.PI / 6.0 + (index / 2) * (Math.PI / 3.0) / (sideCount - 1);
                Assert(spread >= -Math.PI / 6.0 - 1e-9 && spread <= Math.PI / 6.0 + 1e-9,
                    "Reward spread exceeded +/-30 deg for rewardCount=" + rewardCount + " index=" + index);
            }
        }
    }

    private static string ReadSource(string sourceDir, string fileName)
    {
        string path = Path.Combine(sourceDir, fileName);
        Assert(File.Exists(path), "Missing source file: " + path);
        return File.ReadAllText(path);
    }

    private static void TestPunchoutHudNoDefaultFontOverride(string sourceDir)
    {
        string text = ReadSource(sourceDir, "EtgMultiplayerMinigameAuthority.cs");
        Assert(!text.Contains(".Font = manager.DefaultFont"), "Punchout HUD must not overwrite .Font = manager.DefaultFont.");
        Assert(!Regex.IsMatch(text, @"\b(timer|phase|label)\s*\.Font\s*="), "Punchout HUD must not directly assign label.Font without Atlas sync.");
    }

    private static void TestMenuAndPauseUseLabelFontApply(string sourceDir)
    {
        string menu = ReadSource(sourceDir, "EtgMultiplayerMenu.cs");
        Assert(menu.Contains("LabelFont.Apply(label, source.Font);"), "EtgMultiplayerMenu.cs must use LabelFont.Apply(label, source.Font).");
        Assert(!menu.Contains("label.Font = source.Font;"), "EtgMultiplayerMenu.cs must not assign label.Font directly.");

        string pause = ReadSource(sourceDir, "EtgMultiplayerPersonalPause.cs");
        Assert(pause.Contains("LabelFont.Apply(notice, font.Font);"), "EtgMultiplayerPersonalPause.cs must use LabelFont.Apply(notice, font.Font).");
        Assert(!pause.Contains("notice.Font = font.Font;"), "EtgMultiplayerPersonalPause.cs must not assign notice.Font directly.");
    }

    private static void TestPunchoutLootContract(string sourceDir)
    {
        string text = ReadSource(sourceDir, "EtgMultiplayerMinigameAuthority.cs");
        Assert(text.Contains("if (!SpawnParallelPunchoutLoot(terminal.TeamKeys, terminal.Rewards)) return;"),
            "SettleHostParallelPunchout must defer settlement if SpawnParallelPunchoutLoot returns false.");
        Assert(text.Contains("GroundDropPosition.TryResolve(targetRoom, requested, false, out parallelPunchoutLootPositions[index])"),
            "Punchout keys must resolve via GroundDropPosition.TryResolve.");
        Assert(text.Contains("GroundDropPosition.TryResolve(targetRoom, requested, false, out parallelPunchoutLootPositions[6 + index])"),
            "Punchout rewards must resolve via GroundDropPosition.TryResolve.");
        Assert(text.Contains("parallelPunchoutLootPending = false;"),
            "ClearParallelPunchoutRuntime/Settle must clear parallelPunchoutLootPending.");
    }

    private static void TestMidRunCatchUpContract(string sourceDir)
    {
        string text = ReadSource(sourceDir, "EtgMultiplayerMidRunJoin.cs");
        Assert(text.Contains("int total = pkg.Guns + pkg.Passives + pkg.Keys + (pkg.Shells > 0 ? 1 : 0);"),
            "MidRunCatchUp must resolve all 4 reward categories.");
        Assert(text.Contains("if (!GroundDropPosition.TryResolve(room, requested, false, out midRunCatchUpPositions[index]))"),
            "MidRunCatchUp must validate each offset via GroundDropPosition.TryResolve.");
        Assert(text.Contains("midRunCatchUpPendingSlots.Add(slot);"),
            "MidRunCatchUp must re-queue slot if floor resolution fails.");
    }

    private static void TestOxDropContract(string sourceDir)
    {
        string text = ReadSource(sourceDir, "EtgMultiplayerNpcOxSources.cs");
        int deathIdx = text.IndexOf("public static void NpcOxDeathPostfix(AIActor __instance)", StringComparison.Ordinal);
        Assert(deathIdx >= 0, "Missing NpcOxDeathPostfix.");
        string snippet = text.Substring(deathIdx, Math.Min(1200, text.Length - deathIdx));
        Assert(snippet.Contains("plugin.IsClient) return;"), "NpcOxDeathPostfix must remain host-only (no client-side snap).");
        Assert(snippet.Contains("GroundDropPosition.TryResolve(__instance.ParentRoom, requested, true, out resolved)"),
            "NpcOxDeathPostfix must resolve drop via GroundDropPosition.TryResolve.");
    }

    private static void TestGunslingRecoveryContract(string sourceDir)
    {
        string text = ReadSource(sourceDir, "EtgMultiplayerNpcGunslingTaskRecovery.cs");
        Assert(text.Contains("RequireRecovery(GroundDropPosition.TryResolve(task.king.GetComponent<TalkDoerLite>().GetAbsoluteParentRoom(),"),
            "Gunsling ground recovery must require GroundDropPosition.TryResolve.");
        Assert(text.Contains("LootEngine.SpawnItem(prefab, position, Vector2.zero, 0f, false, false, true);"),
            "Gunsling ground recovery must spawn at resolved position.");
    }

    private static void TestCSharp5SyntaxContract(string sourceDir)
    {
        string[] files = new[]
        {
            "EtgMultiplayerLabelFont.cs",
            "EtgMultiplayerGroundDropPosition.cs"
        };
        for (int i = 0; i < files.Length; i++)
        {
            string text = ReadSource(sourceDir, files[i]);
            Assert(!text.Contains("?."), files[i] + " uses C# 6 null-conditional operator.");
            Assert(!text.Contains("$\""), files[i] + " uses C# 6 string interpolation.");
            Assert(!text.Contains("nameof("), files[i] + " uses C# 6 nameof.");
            Assert(!text.Contains("=>"), files[i] + " uses expression-bodied syntax/lambda.");
        }
    }
}
