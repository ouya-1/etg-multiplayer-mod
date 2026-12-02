using System;
using System.Reflection;
using UnityEngine;

namespace Dungeonator { public class Dungeon { } }

namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo method, HarmonyMethod postfix) { } }
    public class HarmonyMethod { public HarmonyMethod(MethodInfo method) { } }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
}

namespace UnityEngine { public static class Time { public static float unscaledTime; } }

public class PlayerController { public object healthHaver = new object(); }
public class PlayerConsumables { }
public class GameManager
{
    public enum LevelOverrideState { NONE, FOYER, CHARACTER_PAST }
    public static GameManager Instance;
    public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsFoyer, IsLoadingLevel;
    public LevelOverrideState CurrentLevelOverrideState;
}
public class dfSprite { public bool IsVisible; }
public class dfLabel
{
    public bool IsVisible;
    public SpriteParent Parent = new SpriteParent();
    public class SpriteParent
    {
        public readonly dfSprite Sprite = new dfSprite();
        public T GetComponentInChildren<T>() where T : class { return Sprite as T; }
    }
}
public class GameUIRoot { public dfLabel p_playerCoinLabel = new dfLabel(); }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private uint sessionEpoch;
        private int myFloor;
        private int hudLogCount;
        private string hudLog;
        private void LogBoth(string line) { hudLogCount++; hudLog = line; }

        private static void TestConsumablesHud()
        {
            var plugin = new EtgMultiplayerPlugin { sessionStarted = true, sessionEpoch = 1, myFloor = 2 };
            var ui = new GameUIRoot();
            GameManager.Instance = new GameManager();
            Instance = plugin;
            plugin.TickConsumablesHud(ui);
            Check(ui.p_playerCoinLabel.IsVisible && ui.p_playerCoinLabel.Parent.Sprite.IsVisible
                && plugin.hudLogCount == 1 && plugin.hudLog.Contains("-> NONE"), "HUD shows coins and logs the initial scope");
            for (int tick = 0; tick < 200; tick++) plugin.TickConsumablesHud(ui);
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int tick = 0; tick < 10000; tick++) plugin.TickConsumablesHud(ui);
            long bytes = allocated() - before;
            Console.WriteLine("CONSUMABLES_HUD ticks=10000 bytes=" + bytes);
            Check(bytes == 0 && plugin.hudLogCount == 1 && plugin.consumablesHudWrites == 2,
                "steady HUD does not format scope text or rewrite visibility");
            GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.CHARACTER_PAST;
            ConsumablesHudPostfix(ui, null);
            Check(plugin.hudLogCount == 2 && plugin.hudLog.Contains("-> CHARACTER_PAST"), "new HUD scope still logs by name");
            GameManager.Instance.IsFoyer = true;
            plugin.TickConsumablesHud(ui);
            Check(!ui.p_playerCoinLabel.IsVisible && !ui.p_playerCoinLabel.Parent.Sprite.IsVisible
                && plugin.hudLogCount == 2 && plugin.consumablesHudRestores == 2, "foyer restores both native visibility values");
            Instance = null;
        }
    }
}
