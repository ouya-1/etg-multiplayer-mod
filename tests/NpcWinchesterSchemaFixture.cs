using System;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
    public static class Time { public static float unscaledTime; }
    public class Coroutine { }
}
public class PlayMakerFSM { }
public class PickupObject { }
public class GameObject { }
public class Gun : PickupObject { }
public class Projectile { }
public class PlayerController { }
public class Chest { }
public class ArtfulDodgerRoomController { }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}
public static class PickupObjectDatabase
{
    public static bool Cold = true;
    public static int Lookups;
    public static PickupObject GetById(int id)
    {
        Lookups++;
        return Cold ? null : new PickupObject();
    }
}
public class PlayerStats { public enum StatType { Health } }
public class StatModifier
{
    public enum ModifyMethod { ADDITIVE, MULTIPLICATIVE }
    public PlayerStats.StatType statToBoost;
    public ModifyMethod modifyType;
    public float amount;
    public bool isMeatBunBuff;
}
public static class SaveManager { public enum SaveSlot { A, B, C, D } }
