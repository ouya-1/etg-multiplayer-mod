using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Linq;
using BepInEx;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("com.local.etg.generationprobe", "Generation Probe", "1.0.0")]
public sealed class GenerationProbe : BaseUnityPlugin
{
    private static StreamWriter trace;
    private static bool active, emptyFlags, uniformInputs;
    private string output;
    private static string label;
    private static int reads;
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private void Awake()
    {
        output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!File.Exists(Path.Combine(output, "generation-probe-owned.txt")))
            throw new InvalidOperationException("Not an isolated probe runtime.");
        // 存档隔离：preloader patcher 在本机不可用，改为统一在此处覆盖 SavePath（见 ProbeIsolationEvidence）。
        ProbeIsolationEvidence.EnsureIsolatedSavePath(output);
        ProbeIsolationEvidence.Record(output);
        SaveManager.PreventMidgameSaveDeletionOnExit = true;
        Directory.CreateDirectory(SaveManager.SavePath);
        TestDesktopGuard.Install();
        Foyer.DoIntroSequence = false;
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        trace = new StreamWriter(Path.Combine(output, "generation.tsv"), false, Encoding.UTF8);
        trace.AutoFlush = false;
        Harmony h = new Harmony("com.local.etg.generationprobe");
        h.Patch(AccessTools.Method(typeof(GameStatsManager), "GetFlag", new[] { typeof(GungeonFlags) }),
            postfix: new HarmonyMethod(typeof(GenerationProbe), "Flag"));
        h.Patch(AccessTools.Method(typeof(DungeonPrerequisite), "CheckConditionsFulfilled", Type.EmptyTypes),
            postfix: new HarmonyMethod(typeof(GenerationProbe), "Prerequisite"));
        h.Patch(AccessTools.Method(typeof(LoopFlowBuilder), "NotifyPlacedRoomData"),
            prefix: new HarmonyMethod(typeof(GenerationProbe), "SelectedRoom"));
        h.Patch(AccessTools.Method(typeof(BraveRandom), "GenerationRandomValue"),
            postfix: new HarmonyMethod(typeof(GenerationProbe), "RandomRead"));
        h.Patch(AccessTools.Method(typeof(PrototypeDungeonRoom), "UpdatePrecalculatedData"),
            prefix: new HarmonyMethod(typeof(GenerationProbe), "Precalculated"));
        // 统一输入模式：把生成期所有存档叶子读取强制为固定权威值，验证“统一读取⇒布局一致”。
        Type gsm = typeof(GameStatsManager);
        PatchLeaf(h, AccessTools.Method(gsm, "GetPlayerStatValue", new[] { typeof(TrackedStats) }), "LeafStat");
        PatchLeaf(h, AccessTools.Method(gsm, "GetPlayerMaximum", new[] { typeof(TrackedMaximums) }), "LeafMax");
        PatchLeaf(h, AccessTools.Method(gsm, "GetCharacterSpecificFlag", new[] { typeof(CharacterSpecificGungeonFlags) }), "LeafCharFlag1");
        PatchLeaf(h, AccessTools.Method(gsm, "GetCharacterSpecificFlag", new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags) }), "LeafCharFlag2");
        PatchLeaf(h, AccessTools.Method(gsm, "QueryEncounterable", new[] { typeof(string) }), "LeafEncStr");
        PatchLeaf(h, AccessTools.Method(gsm, "QueryEncounterable", new[] { typeof(EncounterDatabaseEntry) }), "LeafEncEntry");
        PatchLeaf(h, AccessTools.Method(gsm, "QueryEncounterable", new[] { typeof(EncounterTrackable) }), "LeafEncTrack");
        PatchLeaf(h, AccessTools.Method(gsm, "QueryRoomEncountered", new[] { typeof(string) }), "LeafRoomStr");
        PatchLeaf(h, AccessTools.Method(gsm, "QueryRoomEncountered", new[] { typeof(PrototypeDungeonRoom) }), "LeafRoomProto");
    }
    private static void PatchLeaf(Harmony h, MethodInfo target, string hook)
    {
        if (target == null) { trace.WriteLine("LEAF-MISSING\t" + hook); return; }
        h.Patch(target, postfix: new HarmonyMethod(typeof(GenerationProbe), hook));
    }
    // 叶子统一：仅在统一输入模式下覆盖返回值；否则原样记录。固定权威值 = 全 false / 全 0。
    public static void LeafStat(TrackedStats __0, ref float __result) { if (uniformInputs) __result = 0f; }
    public static void LeafMax(TrackedMaximums __0, ref float __result) { if (uniformInputs) __result = 0f; }
    public static void LeafCharFlag1(CharacterSpecificGungeonFlags __0, ref bool __result) { if (uniformInputs) __result = false; }
    public static void LeafCharFlag2(PlayableCharacters __0, CharacterSpecificGungeonFlags __1, ref bool __result) { if (uniformInputs) __result = false; }
    public static void LeafEncStr(string __0, ref int __result) { if (uniformInputs) __result = 0; }
    public static void LeafEncEntry(EncounterDatabaseEntry __0, ref int __result) { if (uniformInputs) __result = 0; }
    public static void LeafEncTrack(EncounterTrackable __0, ref int __result) { if (uniformInputs) __result = 0; }
    public static void LeafRoomStr(string __0, ref int __result) { if (uniformInputs) __result = 0; }
    public static void LeafRoomProto(PrototypeDungeonRoom __0, ref int __result) { if (uniformInputs) __result = 0; }
    // 生成前把无法 hook 的 public 字段强制为固定权威值（同进程实验可直接写）。
    private static void ForceUniformFields()
    {
        GameStatsManager s = GameStatsManager.Instance;
        if (s == null) return;
        s.isChump = false;
        s.isTurboMode = false;
        s.rainbowRunToggled = false;
        s.AccumulatedBeetleMerchantChance = 0f;
        s.AccumulatedUsedBeetleMerchantChance = 0f;
        s.CurrentRobotArmFloor = 0;
        s.NumberRunsValidCellWithoutSpawn = 0;
    }
    public static void Flag(GungeonFlags __0, ref bool __result)
    {
        if (uniformInputs) __result = false;
        if (!active) return;
        if (emptyFlags) __result = false;
        trace.WriteLine(label + "\tflag\t" + __0 + "\t" + __result);
    }
    public static void Prerequisite(DungeonPrerequisite __instance, bool __result)
    {
        if (!active) return;
        reads++;
        trace.WriteLine(label + "\tprereq\t" + __instance.prerequisiteType + "|" + __instance.saveFlagToCheck
            + "|" + __instance.encounteredObjectGuid + "|" + __instance.statToCheck + "|" + __instance.comparisonValue
            + "\t" + __result);
    }
    public static void SelectedRoom(PrototypeDungeonRoom __0)
    { if (active) trace.WriteLine(label + "\tselect\t" + (__0 == null ? "<null>" : __0.name)); }
    public static void RandomRead(float __result)
    { if (active) trace.WriteLine(label + "\trandom\t" + __result.ToString("R")); }
    public static void Precalculated(PrototypeDungeonRoom __instance)
    { if (active) trace.WriteLine(label + "\tprecalc\t" + __instance.name); }
    private IEnumerator Start()
    {
        float deadline = Time.realtimeSinceStartup + 90;
        while (!GameManager.HasInstance || !GameStatsManager.HasInstance || GameManager.Instance.IsLoadingLevel
            || UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>() == null)
        {
            if (Time.realtimeSinceStartup > deadline) { Finish("FAIL startup timeout"); yield break; }
            yield return null;
        }
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-etgm-startup-only") >= 0)
        {
            trace.WriteLine("CHECK True isolated native main menu ready");
            Finish("PASS startup probe completed");
            yield break;
        }
        int modeIndex = Array.IndexOf(args, "-etgm-gen-mode");
        string requestedMode = modeIndex >= 0 ? args[modeIndex + 1] : "all";
        int seedIndex = Array.IndexOf(args, "-etgm-gen-seed");
        int[] requestedSeeds = seedIndex >= 0 ? ParseIntList(args[seedIndex + 1], new[] { 860829715, 861003981 }) : new[] { 860829715, 861003981 };
        int floorIndex = Array.IndexOf(args, "-etgm-gen-floor");
        int[] requestedFloors = floorIndex >= 0 ? ParseIntList(args[floorIndex + 1], new[] { 1 }) : new[] { 1 };
        bool selfTest = Array.IndexOf(args, "-etgm-gen-self-test") >= 0;
        bool selfTestWrong = Array.IndexOf(args, "-etgm-gen-self-test-wrong") >= 0;
        if (selfTest || selfTestWrong)
        {
            const string expectedGuid = "4b992de5b4274168a8878ef9bf7ea36b";
            string injectedValue = selfTestWrong ? "00000000000000000000000000000000" : expectedGuid;
            PrototypeDungeonRoom injected = ScriptableObject.CreateInstance<PrototypeDungeonRoom>();
            injected.placedObjects = new List<PrototypePlacedObjectData>();
            injected.placedObjects.Add(new PrototypePlacedObjectData { enemyBehaviourGuid = injectedValue });
            int injectedPlaced;
            string injectedGuid = BossGuidFromPrototype(injected, out injectedPlaced);
            bool ok = injectedGuid == expectedGuid && injectedPlaced == 1;
            trace.WriteLine("SELFTEST\tBOSSROOM\tInjectedBeholsterRoom\tguid=" + injectedGuid + "\tplaced=" + injectedPlaced);
            trace.WriteLine("CHECK " + ok + " injected BOSSROOM identity");
            Finish(ok ? "PASS generation probe BOSSROOM identity self-test" : "FAIL generation probe BOSSROOM identity self-test");
            yield break;
        }
        int pairsIndex = Array.IndexOf(args, "-etgm-gen-pairs");
        List<int[]> workPairs = new List<int[]>();
        if (pairsIndex >= 0) workPairs.AddRange(ParsePairs(args[pairsIndex + 1]));
        else foreach (int floor in requestedFloors) foreach (int seed in requestedSeeds) workPairs.Add(new[] { floor, seed });
        if (workPairs.Count == 0) throw new InvalidOperationException("No seed/floor pairs requested");
        foreach (int[] pair in workPairs)
        foreach (string mode in requestedMode == "all"
            ? new[] { "native", "repeat", "empty-flags", "yield-noise", "isolated-noise" } : new[] { requestedMode })
        {
            int floor = pair[0]; int seed = pair[1];
            label = seed + "/" + floor + "/" + mode;
            reads = 0;
            emptyFlags = mode == "empty-flags";
            uniformInputs = mode == "uniform-inputs";
            active = true;
            LoopDungeonGenerator generator = null;
            IEnumerator tracker = null;
            try
            {
                GameManager gm = GameManager.Instance;
                GameLevelDefinition definition = gm.GetLevelDefinitionFromName(FloorScene(floor));
                AccessTools.Field(typeof(GameManager), "m_loadingLevel").SetValue(gm, true);
                // #77/Lead 2026-10-25 R2 修正：pin 必须在**本探针清空之前**读，否则恒为 1、无信息量。
                // pinBeforeClear=1 表示上一 run（或别的 harness）留下的钉房残留；生成后再看 pinAfterGen。
                int pinBeforeClear = BossManager.PriorFloorSelectedBossRoom == null ? 0 : 1;
                BossManager.PriorFloorSelectedBossRoom = null;
                BossManager.HasOverriddenCoreBoss = false;
                // timesReachedGungeon / gull02Encountered>0 会让 BossTable_01_BulletKing 通过
                // GlobalPrereqsValid（decompiled/BossManager.cs:44-56）。读不到时**必须**写 unobserved 标记，
                // 不许把「读不到」写成 -1/0（R2 反例：replicaTable=-1 被读成 0）。
                trace.WriteLine(label + "\tPROBESTATE\tpinBeforeClear=" + pinBeforeClear
                    + "\ttimesReachedGungeon=" + TimesReachedGungeonText()
                    + "\tgull02Encountered=" + Gull02EncounteredText());
                gm.CurrentlyGeneratingDungeonPrefab = DungeonDatabase.GetOrLoadByName(definition.dungeonPrefabPath);
                trace.WriteLine(label + "\tlevel\t" + definition.dungeonSceneName + "|" + definition.dungeonPrefabPath + "|" + gm.CurrentlyGeneratingDungeonPrefab.name + "|" + gm.CurrentlyGeneratingDungeonPrefab.tileIndices.tilesetId);
                gm.InitializeForRunWithSeed(seed + 1);
                gm.InitializeForRunWithSeed(seed);
                if (uniformInputs) ForceUniformFields();
                int chosenSeed = gm.CurrentlyGeneratingDungeonPrefab.GetDungeonSeed();
                UnityEngine.Random.InitState(chosenSeed);
                BraveRandom.InitializeWithSeed(chosenSeed);
                if (uniformInputs) ForceUniformFields();
                DungeonFlowLevelEntry entry = definition.flowEntries.Count > 0 ? definition.LovinglySelectDungeonFlow() : null;
                generator = new LoopDungeonGenerator(gm.CurrentlyGeneratingDungeonPrefab, chosenSeed);
                if (entry != null)
                {
                    DungeonFlow flow = FlowDatabase.GetOrLoadByName(entry.flowPath);
                    if (flow == null) flow = FlowDatabase.GetOrLoadByName("Boss Rooms/" + entry.flowPath);
                    if (flow == null) throw new InvalidOperationException("Missing flow " + entry.flowPath);
                    generator.AssignFlow(flow);
                }
                trace.WriteLine(label + "\tflow\t" + (entry == null ? "<default>" : entry.flowPath));
                tracker = generator.GenerateDungeonLayoutDeferred().GetEnumerator();
                if (mode == "isolated-noise")
                {
                    // 产品程序集已作为 BepInEx 插件加载（见 runner：probe-reference 会破坏 fiSettings）。
                    // 直接从已加载程序集取 RandomIsolatedEnumerator，避免再次 LoadFrom 产生第二个副本。
                    Assembly product = typeof(EtgMultiplayer.EtgMultiplayerPlugin).Assembly;
                    Type isolated = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true)
                        .GetNestedType("RandomIsolatedEnumerator", BindingFlags.NonPublic);
                    tracker = (IEnumerator)Activator.CreateInstance(isolated, new object[] { tracker });
                }
            }
            catch (Exception e) { Finish("FAIL " + label + " " + e); yield break; }
            int yields = 0;
            while (true)
            {
                bool more;
                try { more = tracker.MoveNext(); }
                catch (Exception e) { Finish("FAIL " + label + " " + e); yield break; }
                if (!more) break;
                yields++;
                // Every mode must return to Unity so the window can process messages.
                // Preserve the baseline sequence across frames; noise modes deliberately perturb it.
                UnityEngine.Random.State betweenSteps = UnityEngine.Random.state;
                active = false;
                trace.Flush();
                yield return null;
                UnityEngine.Random.state = betweenSteps;
                if (mode == "yield-noise" || mode == "isolated-noise")
                {
                    for (int i = 0; i < 17; i++) UnityEngine.Random.Range(0, 10000);
                }
                active = true;
            }
            active = false;
            DungeonData data = generator.DeferredGeneratedData;
            List<string> rooms = new List<string>();
            foreach (RoomHandler room in data.rooms)
                rooms.Add(room.area.basePosition.x + "," + room.area.basePosition.y + ","
                    + room.area.dimensions.x + "," + room.area.dimensions.y + ","
                    + room.area.PrototypeRoomCategory + "," + room.GetRoomName());
            rooms.Sort(StringComparer.Ordinal);
            string bossRoom = "";
            foreach (string roomLine in rooms)
            {
                string[] parts = roomLine.Split(',');
                if (parts.Length >= 6 && parts[4].IndexOf("BOSS", StringComparison.OrdinalIgnoreCase) >= 0) { bossRoom = parts[5]; break; }
            }
            string bossGuid = ""; int bossPlaced = 0;
            foreach (RoomHandler room in data.rooms)
            {
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
                {
                    bossRoom = room.GetRoomName();
                    bossGuid = BossGuidFromPrototype(room.area.prototypeRoom, out bossPlaced);
                    break;
                }
            }
            trace.WriteLine(label + "\tBOSSROOM\t" + bossRoom + "\tguid=" + bossGuid + "\tplaced=" + bossPlaced);
            uint hash = 2166136261;
            foreach (byte b in Encoding.UTF8.GetBytes(string.Join("|", rooms.ToArray()))) hash = unchecked((hash ^ b) * 16777619);
            trace.WriteLine(label + "\tRESULT\t" + hash.ToString("X8") + "\trooms=" + rooms.Count
                + "\treads=" + reads + "\tyields=" + yields);
            // POSTSTATE 与 PROBESTATE 的差就是「本 run 有没有改到判据输入」（遭遇历史/计数残留）。
            // pinAfterGen=1 说明生成期间 SelectBossRoom 真的写过 pin（可与 pinBeforeClear 区分「残留 vs 自然」）。
            trace.WriteLine(label + "\tPOSTSTATE\tpinAfterGen=" + (BossManager.PriorFloorSelectedBossRoom == null ? 0 : 1)
                + "\ttimesReachedGungeon=" + TimesReachedGungeonText()
                + "\tgull02Encountered=" + Gull02EncounteredText());
            File.WriteAllLines(Path.Combine(output, label.Replace("/", "-") + "-rooms.txt"), rooms.ToArray());
            GameManager.Instance.CurrentlyGeneratingDungeonPrefab = null;
            AccessTools.Field(typeof(GameManager), "m_loadingLevel").SetValue(GameManager.Instance, false);
            yield return null;
        }
        Finish("PASS generation probe completed");
    }
    // R2 纪律：读不到就写 `unobserved(input-missing:<字段>)`，绝不写 -1/0 冒充数值。
    private const string Unobserved = "unobserved(input-missing:";

    private static string TimesReachedGungeonText()
    {
        try
        {
            GameStatsManager stats = GameStatsManager.Instance;
            if (stats == null) return Unobserved + "timesReachedGungeon)";
            int value = Mathf.RoundToInt(stats.GetPlayerStatValue(TrackedStats.TIMES_REACHED_GUNGEON));
            return value.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception) { return Unobserved + "timesReachedGungeon)"; }
    }

    // floor-1 `BossTable_01_BulletKing` 的门槛就是「已遭遇 GatlingGullRoom02」；把该计数打出来，
    // 才能判断某次 run 的 boss 房是 seed 抽签结果还是 prereq 决定的（或进程内历史残留）。
    private static string Gull02EncounteredText()
    {
        try
        {
            BossManager manager = GameManager.Instance == null ? null : GameManager.Instance.BossManager;
            if (manager == null || manager.BossFloorData == null || manager.BossFloorData.Count == 0)
                return Unobserved + "gull02Encountered)";
            BossFloorEntry castle = manager.BossFloorData[0];
            if (castle == null || castle.Bosses == null) return Unobserved + "gull02Encountered)";
            for (int i = 0; i < castle.Bosses.Count; i++)
            {
                GenericRoomTable table = castle.Bosses[i].TargetRoomTable;
                if (table == null || table.includedRooms == null || table.includedRooms.elements == null) continue;
                for (int j = 0; j < table.includedRooms.elements.Count; j++)
                {
                    PrototypeDungeonRoom room = table.includedRooms.elements[j].room;
                    if (room != null && room.name == "GatlingGullRoom02")
                    {
                        GameStatsManager stats = GameStatsManager.Instance;
                        if (stats == null) return Unobserved + "gull02Encountered)";
                        return stats.QueryRoomEncountered(room.GUID).ToString(CultureInfo.InvariantCulture);
                    }
                }
            }
        }
        catch (Exception) { return Unobserved + "gull02Encountered)"; }
        return Unobserved + "gull02Encountered)";
    }

    private static string BossGuidFromPrototype(PrototypeDungeonRoom room, out int placed)
    {
        placed = 0;
        string first = "";
        if (room == null || room.placedObjects == null) return first;
        foreach (PrototypePlacedObjectData obj in room.placedObjects)
        {
            if (obj == null || string.IsNullOrEmpty(obj.enemyBehaviourGuid)) continue;
            placed++;
            if (first.Length == 0) first = obj.enemyBehaviourGuid;
        }
        return first;
    }
    private static string FloorScene(int floor)
    {
        switch (floor)
        {
            case 1: return "tt_castle";
            case 2: return "tt5";
            case 3: return "tt_mines";
            case 4: return "tt_catacombs";
            case 5: return "tt_forge";
            default: throw new InvalidOperationException("Unsupported floor " + floor);
        }
    }
    private static List<int[]> ParsePairs(string text)
    {
        List<int[]> pairs = new List<int[]>();
        if (text == null || text.Trim().Length == 0) return pairs;
        HashSet<string> seen = new HashSet<string>();
        foreach (string part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] bits = part.Trim().Split(':');
            if (bits.Length != 2) throw new InvalidOperationException("INVALID(pairs:entry) " + part);
            int pf, ps;
            if (!int.TryParse(bits[0], out pf) || !int.TryParse(bits[1], out ps) || pf < 1 || pf > 5 || ps <= 0)
                throw new InvalidOperationException("INVALID(pairs:range) " + part);
            string key = pf + ":" + ps;
            if (!seen.Add(key)) throw new InvalidOperationException("INVALID(pairs:duplicate) " + key);
            pairs.Add(new[] { pf, ps });
        }
        if (pairs.Count == 0) throw new InvalidOperationException("INVALID(pairs:empty)");
        return pairs;
    }
    private static int[] ParseIntList(string text, int[] fallback)
    {
        if (text == null || text.Trim().Length == 0) return fallback;
        return text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.Parse(s.Trim())).ToArray();
    }
    private void Finish(string result)
    {
        active = false;
        trace.WriteLine(result);
        trace.Flush();
        trace.Dispose();
        File.WriteAllText(Path.Combine(output, "done.txt"), result);
        Application.Quit();
    }
}
