using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public static class DungeonGenerationTrace
{
    private static string path;
    private static readonly BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Install(string output)
    {
        path = Path.Combine(output, "gen-stages.tsv");
        File.WriteAllText(path, "stage\troom\tunity\tbrave\n");
        Harmony h = new Harmony("com.local.etg.generation.stage.trace");
        Patch(h, typeof(DungeonData), "Apply", "Apply");
        Patch(h, typeof(RoomHandler), "WriteRoomData", "BeforeRoom", "AfterRoom");
        Patch(h, typeof(RoomHandler), "ProcessFeatures", "BeforeFeatures", "AfterFeatures");
        Patch(h, typeof(TK2DDungeonAssembler), "ConstructTK2DDungeon", "Assembly");
        Patch(h, typeof(TK2DInteriorDecorator), "HandleRoomDecoration", "BeforeDecor", "AfterDecor");
        Patch(h, typeof(RewardManager), "GenerationSpawnRewardChestAt", "BeforeChest", "AfterChest");
        Patch(h, typeof(Chest), "Initialize", "BeforeChestInit", "AfterChestInit");
        Patch(h, typeof(Chest), "GenerationDetermineContents", "BeforeContents", "AfterContents");
    }

    private static void Patch(Harmony h, Type type, string method, string before, string after = null)
    {
        h.Patch(AccessTools.Method(type, method),
            prefix: new HarmonyMethod(typeof(DungeonGenerationTrace), before),
            postfix: after == null ? null : new HarmonyMethod(typeof(DungeonGenerationTrace), after));
    }

    private static string Rng(object obj)
    {
        if (obj == null) return "null";
        uint hash = 2166136261;
        foreach (FieldInfo field in obj.GetType().GetFields(Fields))
        {
            object value = field.GetValue(obj);
            Array array = value as Array;
            if (array != null)
            {
                foreach (object item in array)
                    unchecked { hash = (hash ^ Convert.ToUInt32(Convert.ToInt64(item) & 0xffffffffL)) * 16777619; }
            }
            else if (value is int || value is uint)
                unchecked { hash = (hash ^ Convert.ToUInt32(Convert.ToInt64(value) & 0xffffffffL)) * 16777619; }
        }
        return hash.ToString("X8", CultureInfo.InvariantCulture);
    }

    private static void Record(string stage, RoomHandler room)
    {
        if (!GameManager.HasInstance || GameManager.Instance.BestGenerationDungeonPrefab == null
            || GameManager.Instance.BestGenerationDungeonPrefab.LevelOverrideType == GameManager.LevelOverrideState.FOYER)
            return;
        File.AppendAllText(path, stage + "\t" + (room == null ? "-" : room.GetRoomName())
            + "\t" + Rng(UnityEngine.Random.state) + "\t" + Rng(BraveRandom.GeneratorRandom) + "\n");
    }

    public static void Apply() { Record("apply", null); }
    public static void BeforeRoom(RoomHandler __instance) { Record("room-in", __instance); }
    public static void AfterRoom(RoomHandler __instance) { Record("room-out", __instance); }
    public static void BeforeFeatures(RoomHandler __instance) { Record("features-in", __instance); }
    public static void AfterFeatures(RoomHandler __instance) { Record("features-out", __instance); }
    public static void Assembly() { Record("assembly", null); }
    public static void BeforeDecor(RoomHandler __0) { Record("decor-in", __0); }
    public static void AfterDecor(RoomHandler __0) { Record("decor-out", __0); }
    public static void BeforeChest(RoomHandler targetRoom)
    { Record("chest-in", targetRoom); }
    public static void AfterChest(RoomHandler targetRoom, Chest __result)
    { Record("chest-out:" + (__result == null ? "null" : __result.name), targetRoom); }
    public static void BeforeChestInit(Chest __instance)
    { Record("chest-init-in:" + __instance.name, null); }
    public static void AfterChestInit(Chest __instance)
    { Record("chest-init-out:" + __instance.name, null); }
    public static void BeforeContents(Chest __instance)
    { Record("contents-in:" + __instance.name, null); }
    public static void AfterContents(Chest __instance)
    { Record("contents-out:" + __instance.name, null); }
}
