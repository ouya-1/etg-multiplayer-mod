using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float scale) { return new Vector2(value.x / scale, value.y / scale); }
        public static float Distance(Vector2 first, Vector2 second) { return (float)Math.Sqrt((first - second).sqrMagnitude); }
        public IntVector2 ToIntVector2(VectorConversions conversion = VectorConversions.Floor) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
        public Vector3 ToVector3ZUp(float depth) { return new Vector3(); }
    }
    public struct Vector3 { }
    public struct Quaternion { public static Quaternion identity; }
    public static class Time { public static float unscaledTime, realtimeSinceStartup; public static int frameCount; }
    public static class Random { public static float value = 1f; public static int Range(int first, int last) { return first; } }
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
    public class GameObject { public T GetComponent<T>() where T : new() { return new T(); } }
    public class Material { public void SetColor(int property, object color) { } }
    public class Renderer { public Material material = new Material(); }
}
public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) { return new IntVector2(first.x + second.x, first.y + second.y); }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public float GetHashedRandomValue() { return 0f; }
    public static readonly IntVector2[] CardinalsAndOrdinals = { new IntVector2(1,0), new IntVector2(1,1),
        new IntVector2(0,1), new IntVector2(-1,1), new IntVector2(-1,0), new IntVector2(-1,-1),
        new IntVector2(0,-1), new IntVector2(1,-1) };
}
public static class BraveTime
{
    public static float? scaledTime;
    public static float ScaledTimeSinceStartup { get { return scaledTime ?? Time.unscaledTime; } }
}
public class GoopDefinition
{
    public bool usesLifespan = true, eternal, CanBeFrozen, CanBeIgnited, CanBeElectrified, SelfIgnites, ignitionChangesLifetime;
    public float lifespan = 2f, fadePeriod = 1f, selfIgniteDelay, ignitedLifetime = 2f, freezeLifespan;
    public object baseColor32;
    public float GetLifespan(float fraction) { return usesLifespan ? lifespan : float.MaxValue; }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public Dungeon Dungeon = new Dungeon();
}
public class Dungeon { public DungeonData data = new DungeonData(); }
public class DungeonData
{
    public CellData cell = new CellData();
    public bool CheckInBounds(IntVector2 position) { return position.x >= 0 && position.y >= 0; }
    public CellData this[IntVector2 position] { get { return cell; } }
    public void SolidifyLavaInCell(IntVector2 position) { }
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return new RoomHandler(); }
}
public enum CellType { FLOOR }
public class CellData
{
    public bool forceDisallowGoop, forceAllowGoop;
    public CellType type;
    public CellVisualData cellVisualData = new CellVisualData();
    public Action<CellData> OnCellGooped;
    public bool IsLowerFaceWall() { return false; }
}
public class CellVisualData { public enum CellFloorType { Normal, Ice } public bool absorbsDebris; public CellFloorType floorType; }
public class RoomHandler { public void RegisterGoopManagerInRoom(DeadlyDeadlyGoopManager manager) { } }
public class tk2dBaseSprite { public bool usesOverrideMaterial; }
public static class ResourceCache { public static object Acquire(string key) { return new GameObject(); } }
public static class SpawnManager { public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation) { return new GameObject(); } }
public static class BraveMathCollege { public static float SmoothStepToLinearStepInterpolate(float first, float second, float value) { return value; } }
public static class StaticReferenceManager { public static List<DeadlyDeadlyGoopManager> AllGoops = new List<DeadlyDeadlyGoopManager>(); }
public class GoopException { public Vector2 First; public float Second; }
public sealed class IntVector2EqualityComparer : IEqualityComparer<IntVector2>
{
    public bool Equals(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public int GetHashCode(IntVector2 cell) { return unchecked(cell.x * 397 ^ cell.y); }
}
public partial class DeadlyDeadlyGoopManager
{
    public static DeadlyDeadlyGoopManager Current;
    public static readonly Dictionary<IntVector2, DeadlyDeadlyGoopManager> allGoopPositionMap = new Dictionary<IntVector2, DeadlyDeadlyGoopManager>();
    private static readonly List<GoopException> m_goopExceptions = new List<GoopException>();
    internal readonly Dictionary<IntVector2, GoopPositionData> m_goopedCells =
        new Dictionary<IntVector2, GoopPositionData>(new IntVector2EqualityComparer());
    public Dictionary<IntVector2, GoopPositionData> Cells { get { return m_goopedCells; } }
    private static int nextInstanceId;
    private readonly int instanceId = ++nextInstanceId;
    public int GetInstanceID() { return instanceId; }
    public readonly HashSet<IntVector2> m_goopedPositions = new HashSet<IntVector2>();
    public readonly HashSet<IntVector2> Dirty = new HashSet<IntVector2>();
    public readonly bool[,] m_dirtyFlags = new bool[8, 8];
    public readonly List<byte> Calls = new List<byte>();
    public bool Exists { get { return Cells.Count > 0; } }
    public bool ThrowNext;
    public float Age;
    public Action OnEntry;
    public GoopDefinition goopDefinition = new GoopDefinition();
    private bool m_DoGoopSpawnSplashes;
    private GameObject m_genericSplashPrefab;
    private const int TintColorPropertyID = 0;
    public DeadlyDeadlyGoopManager() { StaticReferenceManager.AllGoops.Add(this); }
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition definition)
    {
        foreach (DeadlyDeadlyGoopManager manager in StaticReferenceManager.AllGoops)
            if (ReferenceEquals(manager.goopDefinition, definition)) return manager;
        return null;
    }
    internal void IgniteCell(IntVector2 position) { GoopPositionData data; if (Cells.TryGetValue(position, out data)) data.IsOnFire = true; }
    private void FreezeCell(IntVector2 position) { GoopPositionData data; if (Cells.TryGetValue(position, out data)) data.IsFrozen = true; }
    public void AddGoopLine(Vector2 first, Vector2 second, float radius) { AddGoopCircle(first, radius); }
    public void AddGoopRect(Vector2 first, Vector2 second) { AddGoopedPosition(first.ToIntVector2(), 0f, false, -1, -1); }
    public void AddGoopPoints(List<Vector2> points, float radius, Vector2 excludeCenter, float excludeRadius)
    {
        foreach (Vector2 point in points) AddGoopedPosition(point.ToIntVector2());
    }
    public void IgniteGoopCircle(Vector2 center, float radius) { }
    public void FreezeGoopCircle(Vector2 center, float radius) { }
    public void ElectrifyGoopCircle(Vector2 center, float radius) { }
    public void IgniteGoopLine(Vector2 p1, Vector2 p2, float radius) { }
    public void FreezeGoopLine(Vector2 first, Vector2 second, float radius) { }
    public void ElectrifyGoopLine(Vector2 first, Vector2 second, float radius) { }
}
