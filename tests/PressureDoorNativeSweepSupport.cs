// Surrounding types for executing extracted native collision method bodies.
// Unity, physics scheduling, bit-array storage and pooling are substitutes, not engine execution.
using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

public sealed class ObjectPool<T>
{
    private readonly Func<T> create;
    public ObjectPool(Func<T> create, int capacity, Action<T> cleanup) { this.create = create; }
    public T Allocate() { return create(); }
}
namespace Dungeonator
{
    public partial struct IntVector2
    {
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
        public static IntVector2 Zero { get { return new IntVector2(0, 0); } }
        public static IntVector2 One { get { return new IntVector2(1, 1); } }
        public static IntVector2 Min(IntVector2 a, IntVector2 b) { return new IntVector2(Math.Min(a.x, b.x), Math.Min(a.y, b.y)); }
        public static IntVector2 Max(IntVector2 a, IntVector2 b) { return new IntVector2(Math.Max(a.x, b.x), Math.Max(a.y, b.y)); }
        public static IntVector2 operator +(IntVector2 a, IntVector2 b) { return new IntVector2(a.x + b.x, a.y + b.y); }
        public static IntVector2 operator -(IntVector2 a, IntVector2 b) { return new IntVector2(a.x - b.x, a.y - b.y); }
        public static IntVector2 operator -(IntVector2 a) { return new IntVector2(-a.x, -a.y); }
        public static explicit operator Vector2(IntVector2 a) { return new Vector2(a.x, a.y); }
    }
}
public partial class PixelCollider
{
    private IntVector2 m_position { get { return new IntVector2(MinX, MinY); } }
    private IntVector2 m_dimensions { get { return new IntVector2(Width, Height); } }
    private bool[,] m_bestPixels { get { return Mask; } }
    public IntVector2 Position { get { return m_position; } }
    public IntVector2 Dimensions { get { return m_dimensions; } }
    public IntVector2 UpperRight { get { return m_position + m_dimensions - IntVector2.One; } }
    public bool this[IntVector2 position] { get { return this[position.x, position.y]; } }
    public bool IsSlope;
    public float Slope;
    public Vector2 SlopeStart, SlopeEnd;
    public Func<IntVector2, bool> DirectionIgnorer;
    public Func<Vector2, Vector2> NormalModifier;
    public static List<StepData> m_stepList = new List<StepData>();
}
public partial class CollisionData
{
    public string TileLayerName;
    public IntVector2 TilePosition;
    public static ObjectPool<CollisionData> Pool = new ObjectPool<CollisionData>(() => new CollisionData(), 10, Cleanup);
}
