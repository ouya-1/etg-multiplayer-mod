using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static readonly List<GameObject> spawned = new List<GameObject>();
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
        public static GameObject Instantiate(GameObject prefab)
        {
            GameObject clone = new GameObject(prefab.name);
            spawned.Add(clone);
            return clone;
        }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public sealed class GameObject : Object
    {
        public string name;
        public readonly Transform transform = new Transform();
        public readonly tk2dBaseSprite sprite;
        public GameObject(string value) { name = value; sprite = new tk2dBaseSprite(this); }
        public T GetComponent<T>() where T : class { return sprite as T; }
    }
    public sealed class Transform
    {
        public Transform parent;
        public Vector3 position;
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 operator +(Vector2 first, Vector2 second)
        { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second)
        { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float divisor) { return new Vector2(value.x / divisor, value.y / divisor); }
        public static Vector2 Min(Vector2 first, Vector2 second)
        { return new Vector2(Math.Min(first.x, second.x), Math.Min(first.y, second.y)); }
        public Vector3 ToVector3ZUp() { return new Vector3(x, y, y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector3 WithY(float value) { return new Vector3(x, value, z); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
    }
    public struct Bounds { public Vector3 min, max; }
    public sealed class Material
    {
        public Color tint = new Color(1, 1, 1, 0);
        public bool HasProperty(string property) { return property == "_OverrideColor"; }
        public Color GetColor(string property) { return tint; }
        public void SetColor(string property, Color value) { tint = value; }
    }
    public sealed class Renderer { public readonly Material material = new Material(); }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Min(float value) { return value; }
        public static float Min(float first, float second) { return Math.Min(first, second); }
    }
}

public sealed class tk2dBaseSprite
{
    public readonly GameObject gameObject;
    public readonly Renderer renderer = new Renderer();
    public Vector2 WorldCenter = new Vector2(4, 5);
    public float HeightOffGround;
    public bool usesOverrideMaterial;
    public tk2dBaseSprite(GameObject owner) { gameObject = owner; }
    public Bounds GetBounds() { return new Bounds { min = new Vector3(-.5f, 0, 0), max = new Vector3(.5f, 1, 0) }; }
    public void AttachRenderer(tk2dBaseSprite sprite) { }
}
public class GameActor : UnityEngine.Object
{
    private readonly List<string> m_overrideColorSources = new List<string>();
    public readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
    public Color CurrentOverrideColor = new Color(1, 1, 1, 0);
    public bool HasSourcedOverrideColor(string identifier) { return colors.ContainsKey(identifier); }
    public void RegisterOverrideColor(Color tint, string identifier)
    {
        if (!colors.ContainsKey(identifier)) m_overrideColorSources.Add(identifier);
        colors[identifier] = tint;
        CurrentOverrideColor = tint;
    }
    public void DeregisterOverrideColor(string identifier)
    {
        colors.Remove(identifier);
        m_overrideColorSources.Remove(identifier);
        CurrentOverrideColor = new Color(1, 1, 1, 0);
        foreach (string source in m_overrideColorSources) CurrentOverrideColor = colors[source];
    }
}
public sealed class AIActor : GameActor
{
    public readonly GameObject gameObject = new GameObject("GunNut");
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public tk2dBaseSprite sprite { get { return gameObject.sprite; } }
    public Transform transform { get { return gameObject.transform; } }
}
public sealed class HealthHaver { public bool IsDead; }
public sealed class PixelCollider
{
    public Vector2 UnitBottomLeft = new Vector2(3, 4), UnitTopRight = new Vector2(5, 6), UnitDimensions = new Vector2(2, 2);
}
public sealed class SpeculativeRigidbody { public readonly PixelCollider HitboxPixelCollider = new PixelCollider(); }
public class GameActorEffect
{
    public string effectIdentifier;
    public GameObject OverheadVFX;
    public bool PlaysVFXOnActor;
}
public sealed class GameActorFireEffect : GameActorEffect
{
    public int flameNumPerSquareUnit = 10;
    public bool IsGreenFire;
}
public sealed class GoopDefinition
{
    public GameActorEffect fireEffect, HealthModifierEffect, SpeedModifierEffect, CharmModifierEffect, CheeseModifierEffect;
}
public static class GameOptions
{
    public enum GenericHighMedLowOption { HIGH, MEDIUM, LOW }
}
public static class GameManager
{
    public sealed class OptionValues { public GameOptions.GenericHighMedLowOption ShaderQuality = GameOptions.GenericHighMedLowOption.HIGH; }
    public static OptionValues Options = new OptionValues();
}
public static class GlobalSparksDoer
{
    public enum SparksType { EMBERS_SWIRLING, STRAIGHT_UP_FIRE, STRAIGHT_UP_GREEN_FIRE }
    public static int calls;
    public static void DoRandomParticleBurst(int count, Vector2 minimum, Vector2 maximum, Vector3 velocity,
        float angle, float magnitude, object lifetime, object size, object color, SparksType kind) { calls++; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private bool sessionStarted = true, hosting;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private void LogBoth(string message) { }
        private static int checks, failures;
        private static void Check(string name, bool condition)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin New(bool host)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = host };
            plugin.enemyStates[10] = new EnemyState { actor = new AIActor() };
            plugin.goopDefinitions.Add(new GoopDefinition {
                fireEffect = new GameActorFireEffect { effectIdentifier = "fire" },
                HealthModifierEffect = new GameActorEffect { effectIdentifier = "poison", OverheadVFX = new GameObject("VFX_Poison_Status") },
                CharmModifierEffect = new GameActorEffect { effectIdentifier = "charm", OverheadVFX = new GameObject("VFX_Charm_Status") }
            });
            return plugin;
        }
        private static byte[] Transfer(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, byte flags)
        {
            AIActor actor = host.enemyStates[10].actor;
            byte[] bits = { EnemyDeathProfiles.StatusPoisoned, EnemyDeathProfiles.StatusBurning, EnemyDeathProfiles.StatusFrozen, StatusCharmBit };
            for (int index = 0; index < bits.Length; index++)
            {
                if ((flags & bits[index]) != 0) actor.RegisterOverrideColor(new Color(0, 1, 0, 1), StatusIdentifiers[index]);
                else actor.DeregisterOverrideColor(StatusIdentifiers[index]);
            }
            actor.sprite.renderer.material.tint = actor.CurrentOverrideColor;
            host.sent.Clear(); host.TickEnemyStatus(1);
            if (host.sent.Count == 0) return null;
            byte[] packet = host.sent[0];
            client.HandleEnemyStatus(packet);
            return packet;
        }
        private static GameObject Latest(string name)
        {
            for (int index = UnityEngine.Object.spawned.Count - 1; index >= 0; index--)
                if (UnityEngine.Object.spawned[index].name == name) return UnityEngine.Object.spawned[index];
            return null;
        }
        public static int Main()
        {
            Time.unscaledTime = 10;
            EtgMultiplayerPlugin host = New(true), client = New(false);
            byte fire = EnemyDeathProfiles.StatusBurning, poison = EnemyDeathProfiles.StatusPoisoned;
            byte both = (byte)(fire | poison);
            byte[] first = Transfer(host, client, fire);
            Check("real-wire-keeps-fire-byte", first != null && first.Length == 16 && first[10] == fire);
            EnemyStatusVfx entry = client.enemyStatusVfxByEntity[10];
            Check("fire-has-one-empty-object-slot", entry.identifiers.Count == 1 && entry.objects.Count == 1 && entry.objects[0] == null);
            client.HandleEnemyStatus(first);
            Check("duplicate-fire-does-not-register-again", entry.identifiers.Count == 1 && entry.objects.Count == 1);
            byte[] combined = Transfer(host, client, both);
            GameObject icon = Latest("VFX_Poison_Status");
            Check("real-wire-keeps-both-status-bits", combined != null && combined[10] == both);
            Check("fire-first-poison-owns-its-object-slot", entry.identifiers.Count == 2 && entry.objects.Count == 2
                && entry.identifiers[0] == "fire" && entry.identifiers[1] == "poison" && ReferenceEquals(entry.objects[1], icon));
            int spawnedBefore = UnityEngine.Object.spawned.Count;
            client.HandleEnemyStatus(combined);
            Check("duplicate-overlap-does-not-spawn-again", UnityEngine.Object.spawned.Count == spawnedBefore && entry.identifiers.Count == 2);
            Transfer(host, client, fire);
            Check("poison-clear-destroys-the-real-registered-icon", icon.destroyed);
            Check("poison-clear-keeps-only-empty-fire-slot", entry.identifiers.Count == 1 && entry.objects.Count == 1
                && entry.identifiers[0] == "fire" && entry.objects[0] == null);
            GlobalSparksDoer.calls = 0; client.TickBurningSparks(.2f);
            Check("remaining-fire-still-produces-particles", GlobalSparksDoer.calls > 0);
            Transfer(host, client, 0);
            Check("fire-clear-retires-identifier-and-empty-slot", entry.identifiers.Count == 0 && entry.objects.Count == 0);
            GlobalSparksDoer.calls = 0; client.TickBurningSparks(.2f);
            Check("cleared-fire-no-longer-produces-particles", GlobalSparksDoer.calls == 0);

            host = New(true); client = New(false);
            Transfer(host, client, poison); icon = Latest("VFX_Poison_Status");
            Transfer(host, client, both); entry = client.enemyStatusVfxByEntity[10];
            Check("poison-first-retains-poison-and-empty-fire", entry.identifiers.Count == 2 && entry.objects.Count == 2
                && ReferenceEquals(entry.objects[0], icon) && entry.objects[1] == null);
            Transfer(host, client, poison);
            Check("fire-clear-does-not-destroy-live-poison", !icon.destroyed && entry.identifiers.Count == 1
                && entry.objects.Count == 1 && ReferenceEquals(entry.objects[0], icon));
            Transfer(host, client, 0);
            Check("poison-clear-after-fire-destroys-only-poison", icon.destroyed && entry.identifiers.Count == 0 && entry.objects.Count == 0);
            Transfer(host, client, fire); Transfer(host, client, both);
            GameObject secondIcon = Latest("VFX_Poison_Status");
            client.DropEnemyStatusVfx(10);
            Check("drop-skips-empty-slot-and-destroys-live-icon", secondIcon.destroyed && !client.enemyStatusVfxByEntity.ContainsKey(10));
            Transfer(host, client, 0); Transfer(host, client, fire); Transfer(host, client, both);
            secondIcon = Latest("VFX_Poison_Status"); client.ResetEnemyStatusState();
            Check("reset-cleans-overlap-and-state-tables", secondIcon.destroyed && client.enemyStatusVfxByEntity.Count == 0
                && client.enemyStatusPending.Count == 0 && client.enemyFlashSeqSeen.Count == 0);

            host = New(true); client = New(false); client.enemyStates.Remove(10);
            Transfer(host, client, fire);
            Check("undefined-actor-defers-real-status", client.enemyStatusPending.Count == 1 && client.enemyStatusVfxByEntity.Count == 0);
            AIActor lateActor = new AIActor(); client.enemyStates[10] = new EnemyState { actor = lateActor };
            client.ApplyPendingEnemyStatus(10, lateActor); entry = client.enemyStatusVfxByEntity[10];
            Check("pending-fire-creates-empty-slot", entry.identifiers.Count == 1 && entry.objects.Count == 1 && client.enemyStatusPending.Count == 0);
            Transfer(host, client, both); icon = Latest("VFX_Poison_Status"); Transfer(host, client, fire);
            Check("deferred-fire-followed-by-poison-clears-icon", icon.destroyed && entry.identifiers.Count == 1 && entry.objects.Count == 1);
            Console.WriteLine("checks=" + checks + " failures=" + failures + " nativeExecuted=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
