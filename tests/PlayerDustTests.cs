using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static void Destroy(Object value) { } }
    public class MonoBehaviour : Object { }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public readonly tk2dSprite sprite;
        public PlayerController player;
        public string Name;
        private readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public GameObject() { sprite = new tk2dSprite(this); }
        public T GetComponent<T>() where T : class
        {
            object value;
            if (components.TryGetValue(typeof(T), out value)) return value as T;
            return typeof(T) == typeof(PlayerController) ? player as T : sprite as T;
        }
        public T AddComponent<T>() where T : class, new() { T value = new T(); components.Add(typeof(T),value); return value; }
        public void ReturnToPool()
        {
            foreach (object value in components.Values)
            {
                MethodInfo disable = value.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);
                if (disable != null) disable.Invoke(value, null);
            }
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public struct Quaternion { public static readonly Quaternion identity = new Quaternion(); }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static readonly Color clear = new Color();
    }
    public class Material : Object
    {
        public Color Color;
        public static int Copies;
        public Material() { }
        public Material(Material source) { Color = source.Color; Copies++; }
        public void SetColor(string name, Color color) { Color = color; }
        public Color GetColor(string name) { return Color; }
        public bool HasProperty(string name) { return name == "_OverrideColor"; }
        public bool IsKeywordEnabled(string name) { return false; }
        public void EnableKeyword(string name) { }
        public void DisableKeyword(string name) { }
    }
    public class Renderer
    {
        public GameObject gameObject;
        public Material sharedMaterial = new Material();
        public Material material { get { return sharedMaterial; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        public Color VisibleColor { get { Color color; return block.TryRead("_OverrideColor", out color) ? color : sharedMaterial.Color; } }
        public void GetPropertyBlock(MaterialPropertyBlock destination) { destination.CopyFrom(block); }
        public void SetPropertyBlock(MaterialPropertyBlock source) { block.CopyFrom(source); }
    }
}
public class tk2dBaseSprite
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public tk2dSpriteDefinition CurrentSprite;
    public bool usesOverrideMaterial
    {
        get { return OverrideMaterialMode != SpriteMaterialOverrideMode.NONE; }
        set { OverrideMaterialMode = value ? SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE : SpriteMaterialOverrideMode.NONE; }
    }
    public GameObject gameObject;
    public Transform transform { get { return gameObject.transform; } }
    public readonly Renderer renderer = new Renderer();
    public bool FlipX, FlipY;
    public float HeightOffGround = 0.75f;
    public tk2dBaseSprite(GameObject owner) { gameObject = owner; renderer.gameObject = owner; }
    protected virtual void UpdateMaterial() { }
    public void UpdateZDepth() { Vector3 position = transform.position; position.z = position.y - HeightOffGround; transform.position = position; }
}
public class tk2dSpriteDefinition { public Material materialInst; }
public class tk2dSprite : tk2dBaseSprite { public tk2dSprite(GameObject owner) : base(owner) { } }
public enum PlayableCharacters { Pilot, Convict, Robot, Ninja, Cosmonaut, Soldier, Guide, CoopCultist, Bullet, Eevee, Gunslinger }
namespace Dungeonator
{
public class Dungeon
{
    public readonly DustUpVFX dungeonDustups = new DustUpVFX();
    public readonly SharedDungeonSettings sharedSettingsPrefab = new SharedDungeonSettings();
}
}
public class SharedDungeonSettings
{
    public GameObject additionalCheeseDustup = new GameObject { Name = "cheese" };
    public GameObject additionalWebDustup = new GameObject { Name = "web" };
    public GameObject additionalTableDustup = new GameObject { Name = "table" };
}
public class GameManager { public static GameManager Instance; public static bool HasInstance { get { return Instance != null; } } public PlayerController PrimaryPlayer; public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon(); }
public static class ResourceCache
{
    public static readonly GameObject Ghost = new GameObject { Name = "ghost" }, Rat = new GameObject { Name = "rat" };
    public static UnityEngine.Object Acquire(string path) { return path == "Global VFX/GhostDustUp" ? Ghost : Rat; }
}
public static class CharacterSelectController
{
    public static string GetCharacterPathFromIdentity(PlayableCharacters character) { return character.ToString(); }
}
public static class BraveResources
{
    public static readonly Dictionary<string, GameObject> Players = new Dictionary<string, GameObject>();
    public static UnityEngine.Object Load(string path) { return Players[path]; }
}
public static class SpawnManager
{
    public sealed class Spawn
    {
        public GameObject Prefab, Result;
        public Vector3 Position;
        public bool IgnoresPools;
    }
    public static readonly List<Spawn> Calls = new List<Spawn>();
    public static bool Fail;
    public static GameObject ReuseNext;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    { return SpawnVFX(prefab, position, rotation, false); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
    {
        if (Fail) return null;
        GameObject result = ReuseNext ?? new GameObject { Name = prefab.Name + " instance" };
        ReuseNext = null;
        result.transform.position = position;
        result.sprite.FlipX = prefab.sprite.FlipX;
        result.sprite.FlipY = prefab.sprite.FlipY;
        result.sprite.HeightOffGround = prefab.sprite.HeightOffGround;
        Calls.Add(new Spawn { Prefab = prefab, Result = result, Position = position, IgnoresPools = ignoresPools });
        return result;
    }
}
public class GameActor : UnityEngine.Object
{
    public string Surface = "dry";
    public bool Moving = true, Visible = true, Flying, Falling, Pit, Grounded = true, Frozen, IsGhost, Sliding;
    public float Elapsed = 0.21f, Interval = 0.2f, Multiplier = 1, Timer;
    public GameObject OverrideDustUp;
    public Vector3 Bottom = new Vector3(7, 11, 2);
    public Color WaterTint = new Color(0.2f, 0.4f, 0.7f, 0.6f);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public virtual void Update()
    {
        if ((!Moving || !Visible || Flying || Falling || Pit || !Grounded || Frozen) && !IsGhost) return;
        Timer += Elapsed;
        if (Timer < Interval / Multiplier) return;
        DustUpVFX dust = GameManager.Instance.Dungeon.dungeonDustups;
        SharedDungeonSettings shared = GameManager.Instance.Dungeon.sharedSettingsPrefab;
        if (OverrideDustUp != null) SpawnManager.SpawnVFX(OverrideDustUp, Bottom, Quaternion.identity);
        else if (IsGhost) SpawnManager.SpawnVFX(ResourceCache.Acquire("Global VFX/GhostDustUp") as GameObject, Bottom, Quaternion.identity);
        else if (Sliding)
        {
            GameObject table = SpawnManager.SpawnVFX(shared.additionalTableDustup, new Vector3(Bottom.x + 0.0625f, Bottom.y + 0.25f, Bottom.z), Quaternion.identity);
            if (table != null) { table.sprite.HeightOffGround = 0; table.sprite.UpdateZDepth(); }
        }
        else if (Surface == "water")
        {
            GameObject water = SpawnManager.SpawnVFX(dust.waterDustup, Bottom, Quaternion.identity);
            if (water != null) { water.sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE; water.sprite.renderer.material.SetColor("_OverrideColor", WaterTint); }
            SpawnManager.SpawnVFX(dust.additionalWaterDustup, Bottom, Quaternion.identity, true);
        }
        else if (Surface == "cheese") SpawnManager.SpawnVFX(shared.additionalCheeseDustup, new Vector3(Bottom.x + 0.0625f, Bottom.y - 0.25f, Bottom.z), Quaternion.identity, true);
        else if (Surface == "web") SpawnManager.SpawnVFX(shared.additionalWebDustup, new Vector3(Bottom.x + 0.0625f, Bottom.y - 0.25f, Bottom.z), Quaternion.identity, true);
        else SpawnManager.SpawnVFX(dust.runDustup, Bottom, Quaternion.identity);
        Timer = Surface == "web" ? -Interval / Multiplier : 0;
    }
}
public class PlayerController : GameActor
{
    public PlayableCharacters characterIdentity;
    public GameObject CustomDodgeRollEffect;
    public bool PreviousGrounded = true, Rolling = true;
    public Vector3 Center = new Vector3(8, 13, 1);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void Update()
    {
        base.Update();
        if (!PreviousGrounded && Grounded && !Flying && !Falling && Visible)
            GameManager.Instance.Dungeon.dungeonDustups.InstantiateLandDustup(Center);
        PreviousGrounded = Grounded;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PlayDodgeRollAnimation(Vector2 direction)
    {
        if (!Rolling || !Visible) return;
        if (CustomDodgeRollEffect != null) SpawnManager.SpawnVFX(CustomDodgeRollEffect, Bottom, Quaternion.identity);
        else GameManager.Instance.Dungeon.dungeonDustups.InstantiateDodgeDustup(direction, Bottom);
    }
}
public class DustUpVFX
{
    public GameObject runDustup = new GameObject { Name = "run" }, waterDustup = new GameObject { Name = "water" },
        additionalWaterDustup = new GameObject { Name = "ripple" }, rollLandDustup = new GameObject { Name = "land" };
    public GameObject rollNorthDustup, rollNorthEastDustup = new GameObject { Name = "northeast" },
        rollEastDustup = new GameObject { Name = "east" }, rollSouthEastDustup = new GameObject { Name = "southeast" },
        rollSouthDustup = new GameObject { Name = "south" }, rollSouthWestDustup, rollWestDustup, rollNorthWestDustup;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void InstantiateLandDustup(Vector3 position) { SpawnManager.SpawnVFX(rollLandDustup, position, Quaternion.identity); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void InstantiateDodgeDustup(Vector2 velocity, Vector3 position)
    {
        GameObject prefab; bool flipX = false, flipY = false;
        if (velocity.x == 0 && velocity.y > 0) { prefab = rollNorthDustup ?? rollSouthDustup; flipY = rollNorthDustup == null; }
        else if (velocity.x > 0 && velocity.y > 0) { prefab = rollNorthEastDustup ?? rollNorthWestDustup; flipX = rollNorthEastDustup == null; }
        else if (velocity.x > 0 && velocity.y == 0) { prefab = rollEastDustup ?? rollWestDustup; flipX = rollEastDustup == null; }
        else if (velocity.x > 0) { prefab = rollSouthEastDustup ?? rollSouthWestDustup; flipX = rollSouthEastDustup == null; }
        else if (velocity.x == 0) { prefab = rollSouthDustup ?? rollNorthDustup; flipY = rollSouthDustup == null; }
        else if (velocity.y < 0) { prefab = rollSouthWestDustup ?? rollSouthEastDustup; flipX = rollSouthWestDustup == null; }
        else if (velocity.y == 0) { prefab = rollWestDustup ?? rollEastDustup; flipX = rollWestDustup == null; }
        else { prefab = rollNorthWestDustup ?? rollNorthEastDustup; flipX = rollNorthWestDustup == null; }
        GameObject spawned = SpawnManager.SpawnVFX(prefab, position, Quaternion.identity);
        if (spawned != null) { spawned.sprite.FlipX = flipX; spawned.sprite.FlipY = flipY; }
    }
}
namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, ready = true;
        private byte mySlot;
        private int manualPeer;
        private sealed class Peer { public byte assignedSlot; public uint playerDustSequence; public bool hasPlayerDustSequence; }
        private readonly List<byte[]> sent = new List<byte[]>(), broadcasts = new List<byte[]>();
        private bool LocalVitalsReady() { return ready; }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private static int checks, failures;
        private static void Check(bool passed, string name)
        { checks++; if (!passed) failures++; Console.WriteLine((passed ? "PASS " : "FAIL ") + name); }
        private static EtgMultiplayerPlugin Setup(bool client, out PlayerController player)
        {
            playerDustCaptures.Clear(); playerDustOwner = null; SpawnManager.Calls.Clear(); SpawnManager.Fail = false;
            player = new PlayerController { characterIdentity = PlayableCharacters.Soldier };
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            Instance = new EtgMultiplayerPlugin { IsClient = client, mySlot = client ? (byte)1 : (byte)0 };
            BraveResources.Players.Clear();
            foreach (PlayableCharacters character in Enum.GetValues(typeof(PlayableCharacters)))
                BraveResources.Players[character.ToString()] = new GameObject { player = new PlayerController { characterIdentity = character } };
            return Instance;
        }
        private static List<byte[]> Output(EtgMultiplayerPlugin plugin) { return plugin.IsClient ? plugin.sent : plugin.broadcasts; }
        private static void WireCases()
        {
            PlayerDustEvent value = new PlayerDustEvent { Kind = PlayerDustKind.Run, Sequence = 7, Slot = 2, Character = 5,
                Flags = PlayerDustWire.FlipX, X = 2, Y = 4, Z = 1, Height = 0.75f, Red = 0.2f, Alpha = 0.6f };
            byte[] packet = PlayerDustWire.Build(value, ProtocolRevision);
            PlayerDustEvent read = PlayerDustWire.Read(packet);
            Check(PlayerDustWire.Valid(packet, ProtocolRevision) && read.Kind == value.Kind && read.Sequence == 7
                && read.Slot == 2 && read.X == 2 && read.Height == 0.75f && read.Alpha == 0.6f, "wire-roundtrip");
            foreach (int offset in new[] { 0, 4, 5, 6, 7, 8, 12, 13, 14, 15 })
            {
                byte[] invalid = (byte[])packet.Clone();
                invalid[offset] = offset == 7 ? (byte)(packet[offset] ^ 1) : offset == 8 ? (byte)0 : (byte)255;
                Check(!PlayerDustWire.Valid(invalid, ProtocolRevision), "wire-invalid-" + offset);
            }
            foreach (int offset in Enumerable.Range(0, 8).Select(index => 16 + index * 4))
            {
                byte[] invalid = (byte[])packet.Clone(); Array.Copy(BitConverter.GetBytes(float.NaN), 0, invalid, offset, 4);
                Check(!PlayerDustWire.Valid(invalid, ProtocolRevision), "wire-nan-" + offset);
            }
            Check(!PlayerDustWire.Valid(null, ProtocolRevision) && !PlayerDustWire.Valid(new byte[47], ProtocolRevision)
                && !PlayerDustWire.Valid(new byte[49], ProtocolRevision), "wire-size");
        }
        private static void RunCases()
        {
            PlayerController player;
            foreach (string surface in new[] { "dry", "water", "cheese", "web", "table", "ghost", "rat" })
            {
                EtgMultiplayerPlugin plugin = Setup(false, out player);
                player.Surface = surface; player.Sliding = surface == "table"; player.IsGhost = surface == "ghost";
                if (surface == "rat") player.OverrideDustUp = ResourceCache.Rat;
                player.Update(); List<byte[]> packets = Output(plugin);
                Check(packets.Count == (surface == "water" ? 2 : 1), "capture-run-count-" + surface);
                if (packets.Count == 0) continue;
                PlayerDustEvent value = PlayerDustWire.Read(packets[0]);
                PlayerDustKind expected = surface == "dry" ? PlayerDustKind.Run : surface == "water" ? PlayerDustKind.Water
                    : surface == "cheese" ? PlayerDustKind.Cheese : surface == "web" ? PlayerDustKind.Web : surface == "table" ? PlayerDustKind.Table
                    : surface == "ghost" ? PlayerDustKind.Ghost : PlayerDustKind.RatDoor;
                Check(value.Kind == expected && value.Slot == 0 && PlayerDustWire.Valid(packets[0], ProtocolRevision), "capture-run-kind-" + surface);
                SpawnManager.Spawn original = SpawnManager.Calls[0];
                Check(value.X == original.Result.transform.position.x && value.Y == original.Result.transform.position.y
                    && value.Z == original.Result.transform.position.z && value.Height == original.Result.sprite.HeightOffGround, "capture-final-position-height-" + surface);
                if (surface == "water") Check(value.Red == player.WaterTint.r && value.Green == player.WaterTint.g && value.Alpha == player.WaterTint.a
                    && (value.Flags & PlayerDustWire.WaterColor) != 0 && PlayerDustWire.Read(packets[1]).Kind == PlayerDustKind.Ripple, "capture-water-post-color-and-ripple");
                if (surface == "table") Check(value.Height == 0 && value.Z == player.Bottom.y + 0.25f, "capture-table-post-depth");
                plugin.ReplayPlayerDust(value); SpawnManager.Spawn replay = SpawnManager.Calls.Last();
                Check(replay.Prefab == original.Prefab && replay.IgnoresPools == original.IgnoresPools
                    && replay.Result.transform.position.x == value.X && replay.Result.transform.position.z == value.Z
                    && replay.Result.sprite.HeightOffGround == value.Height, "replay-original-resource-pool-position-" + surface);
                if (surface == "water")
                {
#if SCOPED_PRESENTATION_TINT
                    var renderer = replay.Result.sprite.renderer;
                    Color visible = renderer.VisibleColor;
                    Check(visible.r == value.Red && visible.g == value.Green && visible.b == value.Blue && visible.a == value.Alpha
                        && replay.Result.sprite.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.NONE, "replay-water-color");
                    replay.Result.ReturnToPool();
                    Material shared = renderer.sharedMaterial;
                    int copies = Material.Copies;
                    var foreign = new MaterialPropertyBlock();
                    foreign.SetColor("_Other", new Color(0.1f, 0.2f, 0.3f, 0.75f));
                    renderer.SetPropertyBlock(foreign);
                    SpawnManager.ReuseNext = replay.Result;
                    plugin.ReplayPlayerDust(value);
                    Check(renderer.sharedMaterial == shared && copies == Material.Copies && renderer.VisibleColor.g == value.Green,
                        "replay-water-pool-same-material-no-clone");
                    replay.Result.ReturnToPool();
                    renderer.GetPropertyBlock(foreign);
                    Check(renderer.VisibleColor.a == shared.Color.a && foreign.GetColor("_Other").a == 0.75f,
                        "replay-water-pool-restores-prior-block-and-untinted-material");
                    value.Flags &= unchecked((byte)~PlayerDustWire.WaterColor);
                    SpawnManager.ReuseNext = replay.Result;
                    plugin.ReplayPlayerDust(value);
                    Check(renderer.sharedMaterial == shared && renderer.VisibleColor.a == shared.Color.a,
                        "replay-water-untinted-next-birth-does-not-inherit-tint");
#else
                    Check(replay.Result.sprite.renderer.material.Color.g == value.Green
                        && replay.Result.sprite.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE, "replay-water-color");
#endif
                }
                Check(playerDustCaptures.Count == 0, "capture-finished-" + surface);
            }
            EtgMultiplayerPlugin paced = Setup(false, out player); player.Elapsed = 0.05f;
            for (int frame = 0; frame < 3; frame++) player.Update();
            Check(paced.broadcasts.Count == 0, "capture-native-timer-before-threshold"); player.Update();
            Check(paced.broadcasts.Count == 1, "capture-native-timer-event-only");
            foreach (string excluded in new[] { "hidden", "flying", "falling", "pit", "air", "ice", "stationary" })
            {
                EtgMultiplayerPlugin plugin = Setup(false, out player);
                player.Visible = excluded != "hidden"; player.Flying = excluded == "flying"; player.Falling = excluded == "falling";
                player.Pit = excluded == "pit"; player.Grounded = excluded != "air"; player.Frozen = excluded == "ice"; player.Moving = excluded != "stationary";
                player.Update(); Check(plugin.broadcasts.Count == 0, "capture-original-no-event-" + excluded);
            }
            EtgMultiplayerPlugin noActor = Setup(false, out player); new GameActor().Update();
            Check(noActor.broadcasts.Count == 0, "capture-no-ai-attribution");
            noActor.ready = false; player.Update(); Check(noActor.broadcasts.Count == 0, "capture-offline-native-only");
            noActor = Setup(false, out player); SpawnManager.Fail = true; player.Update();
            Check(noActor.broadcasts.Count == 0, "capture-failed-spawn-not-event");
        }
        private static void RollLandCases()
        {
            PlayerController player;
            Vector2[] directions = { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(1, -1),
                new Vector2(0, -1), new Vector2(-1, -1), new Vector2(-1, 0), new Vector2(-1, 1) };
            for (int index = 0; index < directions.Length; index++)
            {
                EtgMultiplayerPlugin plugin = Setup(true, out player); player.PlayDodgeRollAnimation(directions[index]);
                Check(plugin.sent.Count == 1, "capture-roll-event-" + index);
                if (plugin.sent.Count == 0) continue;
                PlayerDustEvent value = PlayerDustWire.Read(plugin.sent[0]);
                Check(((value.Flags & PlayerDustWire.FlipX) != 0) == (index >= 5)
                    && ((value.Flags & PlayerDustWire.FlipY) != 0) == (index == 0), "capture-roll-final-flips-" + index);
                GameObject original = SpawnManager.Calls[0].Prefab; plugin.ReplayPlayerDust(value);
                Check(SpawnManager.Calls.Last().Prefab == original && SpawnManager.Calls.Last().Result.sprite.FlipX == (index >= 5)
                    && SpawnManager.Calls.Last().Result.sprite.FlipY == (index == 0), "replay-roll-resource-flips-" + index);
            }
            EtgMultiplayerPlugin custom = Setup(false, out player); player.characterIdentity = PlayableCharacters.Bullet;
            player.CustomDodgeRollEffect = new GameObject { Name = "bullet-custom" };
            BraveResources.Players[PlayableCharacters.Bullet.ToString()].player.CustomDodgeRollEffect = player.CustomDodgeRollEffect;
            player.PlayDodgeRollAnimation(new Vector2(0, 1));
            Check(custom.broadcasts.Count == 1, "capture-custom-count");
            if (custom.broadcasts.Count > 0)
            {
                PlayerDustEvent value = PlayerDustWire.Read(custom.broadcasts[0]); custom.ReplayPlayerDust(value);
                Check(value.Kind == PlayerDustKind.Custom && value.Character == 8 && SpawnManager.Calls.Last().Prefab == player.CustomDodgeRollEffect,
                    "capture-custom-selection-not-directional");
            }
            EtgMultiplayerPlugin land = Setup(true, out player); player.Moving = false; player.PreviousGrounded = false; player.Update();
            Check(land.sent.Count == 1, "capture-land-edge");
            if (land.sent.Count > 0) { PlayerDustEvent value = PlayerDustWire.Read(land.sent[0]); Check(value.Kind == PlayerDustKind.Land
                && value.X == player.Center.x && value.Y == player.Center.y, "capture-land-original-center"); }
            player.Update(); Check(land.sent.Count == 1, "capture-land-not-body-frame-repeat");
        }
        private static void RoutingCases()
        {
            PlayerController player;
            EtgMultiplayerPlugin client = Setup(true, out player); player.Update();
            Check(client.sent.Count == 1, "uplink-client-captured"); if (client.sent.Count == 0) return;
            byte[] packet = client.sent[0]; Peer peer = new Peer { assignedSlot = 1 };
            EtgMultiplayerPlugin host = Setup(false, out player); host.HandlePlayerDustUplink(packet, peer);
            Check(host.broadcasts.Count == 1 && SpawnManager.Calls.Count == 1, "uplink-host-replay-and-relay");
            host.HandlePlayerDustUplink(packet, peer); Check(host.broadcasts.Count == 1 && SpawnManager.Calls.Count == 1, "uplink-duplicate-once");
            Peer wrong = new Peer { assignedSlot = 2 }; host.HandlePlayerDustUplink(packet, wrong);
            Check(host.broadcasts.Count == 1 && !wrong.hasPlayerDustSequence, "uplink-slot-authority");
            if (host.broadcasts.Count == 0) return;
            byte[] relay = host.broadcasts[0]; client = Setup(true, out player); client.HandlePlayerDust(relay);
            Check(SpawnManager.Calls.Count == 0, "downlink-owner-no-echo");
            client.mySlot = 2; client.hasPlayerDustSeen = false; client.HandlePlayerDust(relay); client.HandlePlayerDust(relay);
            Check(SpawnManager.Calls.Count == 1, "downlink-observer-dedup");
            client.hasPlayerDustSeen = false; client.HandlePlayerDust(relay);
            Check(SpawnManager.Calls.Count == 2, "fixture-reset-allows-current-floor-sequence");
        }
        private static void NativeFacts(string path, string source)
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(path))
            {
                foreach (string typeName in new[] { "GameActor", "PlayerController", "DustUpVFX" })
                {
                    TypeDefinition type = native.MainModule.Types.Single(candidate => candidate.FullName == typeName);
                    string[] names = typeName == "GameActor" ? new[] { "Update" } : typeName == "PlayerController"
                        ? new[] { "Update", "PlayDodgeRollAnimation" } : new[] { "InstantiateLandDustup", "InstantiateDodgeDustup" };
                    foreach (string name in names)
                    {
                        MethodDefinition method = type.Methods.Single(candidate => candidate.Name == name);
                        int expected = typeName == "GameActor" ? 8 : typeName == "PlayerController" ? (name == "Update" ? 0 : 1)
                            : name == "InstantiateLandDustup" ? 1 : 16;
                        int count = method.Body.Instructions.Count(instruction => instruction.Operand is MethodReference
                            && ((MethodReference)instruction.Operand).DeclaringType.FullName == "SpawnManager"
                            && ((MethodReference)instruction.Operand).Name == "SpawnVFX");
                        Check(count == expected, "cecil-original-spawn-sites-" + typeName + "-" + name);
                        foreach (MethodReference spawn in method.Body.Instructions.Select(instruction => instruction.Operand as MethodReference)
                            .Where(candidate => candidate != null && candidate.DeclaringType.FullName == "SpawnManager" && candidate.Name == "SpawnVFX"))
                            Check((spawn.Parameters.Count == 3 || spawn.Parameters.Count == 4)
                                && spawn.Parameters[1].ParameterType.FullName == "UnityEngine.Vector3", "cecil-spawn-signature-" + typeName + "-" + name);
                    }
                }
            }
            string mod = File.ReadAllText(Path.Combine(source, "EtgMultiplayerMod.cs"));
            string world = File.ReadAllText(Path.Combine(source, "EtgMultiplayerWorld.cs"));
            Check((mod.Contains("InstallPlayerDustHooks(h);") || mod.Contains("() => InstallPlayerDustHooks(h)")) && mod.Contains("return PlayerDustWire.Valid(data, ProtocolRevision);")
                && mod.Contains("if (IsClient) HandlePlayerDust(data);"), "static-install-shape-downlink");
            Check(world.Contains("|| type == PlayerDustWire.Message") && world.Contains("HandlePlayerDustUplink(packet, connection);"), "static-world-uplink");
            Check(mod.Contains("playerDustCaptures.Clear();") && mod.Contains("playerDustOwner = null;")
                && mod.Contains("hasPlayerDustSeen = false;"), "static-floor-clear");
        }
        public static int Main(string[] args)
        {
            int unexpected = 0;
            try
            {
                new EtgMultiplayerPlugin().InstallPlayerDustHooks(new Harmony("etgm.tests.player-dust"));
                WireCases(); RunCases(); RollLandCases(); RoutingCases(); NativeFacts(args[0], args[1]);
            }
            catch (Exception error) { unexpected++; Console.WriteLine("UNEXPECTED " + error); }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " unexpected=" + unexpected + " nativeUnityExecution=false");
            return failures == 0 && unexpected == 0 ? 0 : 1;
        }
    }
}
