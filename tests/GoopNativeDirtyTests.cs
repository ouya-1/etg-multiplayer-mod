using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public static class Time
    {
        public static int frameCount = 100;
        public static float realtimeSinceStartup = 10f;
    }

    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
    }
}

public struct IntVector2 : IEquatable<IntVector2>
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public bool Equals(IntVector2 other) { return x == other.x && y == other.y; }
    public override bool Equals(object other) { return other is IntVector2 && Equals((IntVector2)other); }
    public override int GetHashCode() { return x * 397 ^ y; }
    public override string ToString() { return x + "," + y; }
}

public partial class DeadlyDeadlyGoopManager
{
    public sealed class GoopPositionData
    {
        public int baseIndex, GoopUpdateBin, hasBeenFrozen, lastSourceID, frameGooped;
        public int NeighborsAsInt, NeighborsAsIntFuckDiagonals;
        public uint elecTriggerSemaphore;
        public bool IsOnFire, IsElectrified, IsFrozen, eternal, selfIgnites, lifespanOverridden;
        public bool HasPlayedFireIntro, HasPlayedFireOutro, unfrozeLastFrame;
        public float remainingLifespan, remainingFireTimer, remainingFreezeTimer, remainingElecTimer;
        public float remainingElectrifiedTime, remainingTimeTilSelfIgnition, totalOnFireTime, totalFrozenTime;
    }

    public readonly Dictionary<IntVector2, GoopPositionData> m_goopedCells =
        new Dictionary<IntVector2, GoopPositionData>();
    private readonly HashSet<IntVector2> m_goopedPositions = new HashSet<IntVector2>();
    private readonly Hashtable m_containedActors = new Hashtable();
    private readonly bool[,] m_dirtyFlags = new bool[8, 8];
    public int Adds, Removes;

    public GoopPositionData Seed(IntVector2 cell)
    {
        GoopPositionData data = new GoopPositionData { remainingLifespan = 8f,
            frameGooped = Time.frameCount };
        m_goopedCells.Add(cell, data);
        m_goopedPositions.Add(cell);
        return data;
    }

    public void AddGoopedPosition(IntVector2 cell, float fraction, bool suppressSplashes,
        int sourceId, int sourceFrameCount)
    {
        Adds++;
        GoopPositionData data;
        if (!m_goopedCells.TryGetValue(cell, out data))
        {
            data = Seed(cell);
            SetDirty(cell);
        }
        else if (data.remainingLifespan < 1f) SetDirty(cell);
        data.remainingLifespan = Math.Max(data.remainingLifespan, 8f);
    }

    public void RemoveGoopedPosition(IntVector2 cell)
    {
        Removes++;
        m_goopedCells.Remove(cell);
        m_goopedPositions.Remove(cell);
        SetDirty(cell);
    }

    private void IgniteCell(IntVector2 cell) { }
    public static void ForceClearGoopsInCell(IntVector2 cell) { }

    public void ClearDirty() { Array.Clear(m_dirtyFlags, 0, m_dirtyFlags.Length); }

    public string DirtyMask()
    {
        List<string> marked = new List<string>();
        for (int horizontal = 0; horizontal < m_dirtyFlags.GetLength(0); horizontal++)
            for (int vertical = 0; vertical < m_dirtyFlags.GetLength(1); vertical++)
                if (m_dirtyFlags[horizontal, vertical]) marked.Add(horizontal + "," + vertical);
        return string.Join(";", marked.ToArray());
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private long goopNativeUnsupported, goopNativeRestoreFails, goopNativeBlockCells, goopNativeBlockExtras;
        private long goopNativeInstalls, goopNativeInstallCells, goopNativeAgeBoxSkips;
        private bool goopNativeInstalling;
        private float goopNativeInstallMsPeak;
        private double goopNativeInstallMsTotal;
        private static int checks, failures;

        private void LogBoth(string value) { Console.WriteLine(value); }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private static void RestoreCase(IntVector2 cell, string expected, string label)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            DeadlyDeadlyGoopManager manager = new DeadlyDeadlyGoopManager();
#if GOOP_TYPED_NATIVE
            Check(Object.ReferenceEquals(GoopNativeCells(manager), manager.m_goopedCells), label + "-native-storage");
#else
            plugin.ProbeGoopNativeAdapter();
            Check(goopLens.supported, label + "-native-probe");
#endif
            DeadlyDeadlyGoopManager.GoopPositionData data = manager.Seed(cell);
            manager.ClearDirty();
            GoopNativeCell record = new GoopNativeCell {
                occupied = true, remainingLifespan = 7f, isFrozen = true, isElectrified = true,
                remainingFreezeTimer = 4f, remainingElectrifiedTime = 3f, frameGooped = (uint)Time.frameCount };
            int restored = plugin.GoopNativeRestoreBatch(manager, new List<IntVector2> { cell },
                new List<GoopNativeCell> { record }, false, -1, -1, null, false);
            Check(restored == 1 && manager.Adds == 1 && manager.Removes == 0,
                label + "-existing-cell-restored-once");
            Check(data.IsFrozen && data.IsElectrified && data.remainingLifespan == 7f
                && data.remainingFreezeTimer == 4f && data.remainingElectrifiedTime == 3f,
                label + "-snapshot-state-installed");
            string actual = manager.DirtyMask();
            Check(actual == expected, label + "-native-chunk-mask expected=" + expected + " actual=" + actual);
        }

        private static void AgeCase(IntVector2 cell, string expected, string label)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
#if !GOOP_TYPED_NATIVE
            plugin.ProbeGoopNativeAdapter();
#endif
            DeadlyDeadlyGoopManager manager = new DeadlyDeadlyGoopManager();
            DeadlyDeadlyGoopManager.GoopPositionData data = manager.Seed(cell);
            int aged = plugin.GoopNativeAgeCells(manager,
                new GoopOpWire { kind = GoopWire.OpAddCell, ax = cell.x, ay = cell.y }, 2f, 8f);
            Check(aged == 1 && data.remainingLifespan == 6f, label + "-replay-aged");
            Check(manager.Adds == 0 && manager.Removes == 0, label + "-no-native-creation-or-deletion");
            string actual = manager.DirtyMask();
            Check(actual == expected, label + "-age-chunk-mask expected=" + expected + " actual=" + actual);
        }

        private static void AgeControls()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
#if !GOOP_TYPED_NATIVE
            plugin.ProbeGoopNativeAdapter();
#endif
            DeadlyDeadlyGoopManager manager = new DeadlyDeadlyGoopManager();
            IntVector2 cell = new IntVector2(42, 63);
            DeadlyDeadlyGoopManager.GoopPositionData data = manager.Seed(cell);
            GoopOpWire operation = new GoopOpWire { kind = GoopWire.OpAddCell, ax = cell.x, ay = cell.y };
            data.frameGooped = Time.frameCount - 1;
            Check(plugin.GoopNativeAgeCells(manager, operation, 2f, 8f) == 0
                && data.remainingLifespan == 8f && manager.DirtyMask() == "", "previous-frame-cell-unchanged");
            data.frameGooped = Time.frameCount;
            data.remainingLifespan = float.MaxValue;
            Check(plugin.GoopNativeAgeCells(manager, operation, 2f, 8f) == 0
                && data.remainingLifespan == float.MaxValue && manager.DirtyMask() == "", "eternal-cell-unchanged");
            data.remainingLifespan = 6f;
            Check(plugin.GoopNativeAgeCells(manager, operation, 2f, 8f) == 0
                && data.remainingLifespan == 6f && manager.DirtyMask() == "", "already-aged-cell-unchanged");
            data.remainingLifespan = 8f;
            Check(plugin.GoopNativeAgeCells(manager, operation, 0f, 8f) == 0
                && data.remainingLifespan == 8f && manager.DirtyMask() == "", "zero-age-cell-unchanged");
        }

        public static int Main()
        {
#if GOOP_TYPED_NATIVE
            goopNativeAdapterReady = true;
#endif
            Check(DeadlyDeadlyGoopManager.GOOP_GRID_SIZE == 0.25f, "shipping-grid-size");
            IntVector2[] cells = { new IntVector2(2, 3), new IntVector2(42, 63),
                new IntVector2(40, 60), new IntVector2(59, 79), new IntVector2(0, 0),
                new IntVector2(159, 159) };
            string[] masks = { "0,0", "2,3", "1,2;1,3;2,2;2,3", "2,3;2,4;3,3;3,4", "0,0", "7,7" };
            string[] names = { "near-origin", "interior", "lower-corner", "upper-corner", "origin", "last-chunk" };
            for (int index = 0; index < cells.Length; index++)
            {
                RestoreCase(cells[index], masks[index], names[index]);
                AgeCase(cells[index], masks[index], names[index]);
            }
            AgeControls();
            Console.WriteLine("GOOP_NATIVE_DIRTY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
