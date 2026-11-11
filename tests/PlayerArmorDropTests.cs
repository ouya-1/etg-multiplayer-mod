using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public class Transform { public Vector3 position; }
    public class GameObject
    {
        public readonly Transform transform = new Transform();
        public readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public T GetComponent<T>() where T : class { return (T)components[typeof(T)]; }
    }
}

public enum PlayableCharacters { Pilot, Convict, Robot, Ninja, Cosmonaut, Soldier }
public class PlayerController
{
    public PlayableCharacters characterIdentity = PlayableCharacters.Soldier;
    public GameObject lostAllArmorVFX, lostAllArmorAltVfx;
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
}
public static class BraveResources
{
    public static GameObject Marine;
    public static object Load(string name)
    {
        if (name != "PlayerMarine") throw new ArgumentException(name);
        return Marine;
    }
}
public class DebrisObject
{
    public readonly Transform transform;
    public float angularVelocity, randomSpin, lastHeight, lastModifier;
    public Vector3 lastForce;
    public int triggers;
    public bool failTrigger;
    public DebrisObject(Transform target) { transform = target; }
    public void Trigger(Vector3 force, float height, float modifier = 1f)
    {
        if (failTrigger) throw new InvalidOperationException("native trigger failure");
        triggers++;
        angularVelocity = randomSpin * modifier;
        lastForce = force; lastHeight = height; lastModifier = modifier;
    }
}
public static class SpawnManager
{
    public static readonly List<GameObject> Prefabs = new List<GameObject>();
    public static readonly List<DebrisObject> Debris = new List<DebrisObject>();
    public static GameObject SpawnDebris(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        Prefabs.Add(prefab);
        GameObject spawned = new GameObject();
        spawned.transform.position = position;
        DebrisObject debris = new DebrisObject(spawned.transform) { randomSpin = -19f };
        spawned.components[typeof(DebrisObject)] = debris;
        Debris.Add(debris);
        return spawned;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, ready = true;
        private byte mySlot;
        private object manualPeer;
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private sealed class Peer
        {
            public int assignedSlot;
            public uint armorDropSequence;
            public bool hasArmorDropSequence;
        }
        private bool LocalVitalsReady() { return ready; }
        private void SendWorldPacket(byte[] packet, object target) { sent.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); return true; }
        private static int checks, failures;
        private static void Check(bool passed, string name)
        {
            checks++;
            if (!passed) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin Setup(byte slot)
        {
            PlayerController authored = new PlayerController {
                lostAllArmorVFX = new GameObject(), lostAllArmorAltVfx = new GameObject()
            };
            BraveResources.Marine = new GameObject();
            BraveResources.Marine.components[typeof(PlayerController)] = authored;
            GameManager.Instance.PrimaryPlayer = new PlayerController {
                lostAllArmorVFX = authored.lostAllArmorVFX, lostAllArmorAltVfx = authored.lostAllArmorAltVfx
            };
            SpawnManager.Prefabs.Clear(); SpawnManager.Debris.Clear();
            Instance = new EtgMultiplayerPlugin { IsClient = slot != 0, mySlot = slot, manualPeer = new object() };
            return Instance;
        }
        private static PlayerArmorDropEvent Sample(byte slot, uint sequence, bool alternate)
        {
            return new PlayerArmorDropEvent { Slot = slot, Sequence = sequence, Alternate = alternate,
                X = 13.25f, Y = 27.75f, Z = -0.125f, Height = 0.5f, Spin = 17.75f };
        }
        private static void Deliver(EtgMultiplayerPlugin client, PlayerArmorDropEvent value)
        {
            byte[] packet = PlayerArmorDropWire.Build(value, ProtocolRevision);
            if (!PlayerArmorDropWire.Valid(packet, ProtocolRevision)) throw new InvalidOperationException("invalid model input");
            client.HandlePlayerArmorDrop(packet);
        }
        private static void CodecCases()
        {
            foreach (byte slot in new byte[] { 0, 1, 2, 3 })
            {
                byte[] packet = PlayerArmorDropWire.Build(Sample(slot, 7, true), ProtocolRevision);
                PlayerArmorDropEvent value = PlayerArmorDropWire.Read(packet);
                Check(PlayerArmorDropWire.Valid(packet, ProtocolRevision) && packet.Length == 32
                    && value.Slot == slot && value.Sequence == 7 && value.Alternate
                    && value.X == 13.25f && value.Y == 27.75f && value.Z == -0.125f
                    && value.Height == 0.5f && value.Spin == 17.75f, "codec exact event values");
            }
            byte[] valid = PlayerArmorDropWire.Build(Sample(1, 1, false), ProtocolRevision);
            Check(!PlayerArmorDropWire.Valid(null, ProtocolRevision)
                && !PlayerArmorDropWire.Valid(new byte[31], ProtocolRevision)
                && !PlayerArmorDropWire.Valid(new byte[33], ProtocolRevision), "codec requires exact packet");
            foreach (int offset in new int[] { 0, 4, 5, 6, 7, 8 })
            {
                byte[] bad = (byte[])valid.Clone(); bad[offset] = offset == 8 ? (byte)0 : offset == 7 ? (byte)254 : (byte)255;
                Check(!PlayerArmorDropWire.Valid(bad, ProtocolRevision), "codec refuses header field " + offset);
            }
            foreach (int offset in new int[] { 12, 16, 20, 24, 28 })
                foreach (float nonfinite in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    byte[] bad = (byte[])valid.Clone();
                    Array.Copy(BitConverter.GetBytes(nonfinite), 0, bad, offset, 4);
                    Check(!PlayerArmorDropWire.Valid(bad, ProtocolRevision), "codec refuses nonfinite at " + offset);
                }
            PlayerArmorDropEvent negativeHeight = Sample(1, 1, false); negativeHeight.Height = -0.5f;
            Check(!PlayerArmorDropWire.Valid(PlayerArmorDropWire.Build(negativeHeight, ProtocolRevision), ProtocolRevision),
                "codec refuses negative starting height");
        }
        private static void CaptureCases()
        {
            EtgMultiplayerPlugin client = Setup(2);
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            GameObject actualPrefab = local.lostAllArmorAltVfx;
            local.lostAllArmorAltVfx = local.lostAllArmorVFX;
            local.lostAllArmorVFX = actualPrefab;
            Transform position = new Transform { position = new Vector3(4.25f, 8.75f, -0.25f) };
            DebrisObject debris = new DebrisObject(position) { randomSpin = 18.5f };
            PlayerArmorDropTrigger(debris, Vector3.zero, 0.5f, 1f, actualPrefab, local);
            Check(debris.triggers == 1 && client.sent.Count == 1 && client.broadcasts.Count == 0,
                "client native trigger first then one uplink");
            if (client.sent.Count == 1)
            {
                PlayerArmorDropEvent captured = PlayerArmorDropWire.Read(client.sent[0]);
                Check(captured.Slot == 2 && captured.Sequence == 1 && captured.Alternate
                    && captured.X == 4.25f && captured.Y == 8.75f && captured.Z == -0.25f
                    && captured.Height == 0.5f && captured.Spin == 18.5f, "capture actual prefab pose and randomized spin");
            }
            debris.failTrigger = true;
            bool failed = false;
            try { PlayerArmorDropTrigger(debris, Vector3.zero, 0.5f, 1f, actualPrefab, local); }
            catch (InvalidOperationException) { failed = true; }
            Check(failed && client.sent.Count <= 1, "native failure is not emitted or swallowed");
            client = Setup(1); local = GameManager.Instance.PrimaryPlayer; client.ready = false;
            debris = new DebrisObject(new Transform());
            PlayerArmorDropTrigger(debris, Vector3.zero, 0.5f, 1f, local.lostAllArmorVFX, local);
            Check(debris.triggers == 1 && client.sent.Count == 0, "inactive session preserves native without event");
            client.ready = true; local.characterIdentity = PlayableCharacters.Pilot;
            PlayerArmorDropTrigger(debris, Vector3.zero, 0.5f, 1f, local.lostAllArmorVFX, local);
            Check(client.sent.Count == 0, "non marine no event");
            local.characterIdentity = PlayableCharacters.Soldier;
            PlayerArmorDropTrigger(debris, Vector3.zero, 0.5f, 1f, local.lostAllArmorVFX, new PlayerController());
            Check(client.sent.Count == 0, "not the local primary no event");
            EtgMultiplayerPlugin host = Setup(0); local = GameManager.Instance.PrimaryPlayer;
            debris = new DebrisObject(new Transform()) { randomSpin = -7.5f };
            PlayerArmorDropTrigger(debris, Vector3.zero, 0.5f, 1f, local.lostAllArmorVFX, local);
            Check(debris.triggers == 1 && host.broadcasts.Count == 1 && host.sent.Count == 0,
                "host native event broadcasts without self replay");
        }
        private static void RelayCases()
        {
            EtgMultiplayerPlugin host = Setup(0);
            Peer source = new Peer { assignedSlot = 2 };
            PlayerArmorDropEvent incoming = Sample(2, 100, true);
            byte[] uplink = PlayerArmorDropWire.Build(incoming, ProtocolRevision);
            host.HandlePlayerArmorDropUplink(uplink, source);
            Check(host.broadcasts.Count == 1 && SpawnManager.Debris.Count == 1 && source.armorDropSequence == 100,
                "host accepts connected owner and replays once");
            if (host.broadcasts.Count == 1)
                Check(PlayerArmorDropWire.Read(host.broadcasts[0]).Sequence == 1,
                    "relay uses host sequence not client sequence");
            host.HandlePlayerArmorDropUplink(uplink, source);
            Check(host.broadcasts.Count <= 1 && SpawnManager.Debris.Count <= 1, "duplicate uplink no second broadcast");
            incoming.Sequence = 99;
            host.HandlePlayerArmorDropUplink(PlayerArmorDropWire.Build(incoming, ProtocolRevision), source);
            Check(host.broadcasts.Count <= 1, "old uplink ignored");
            incoming.Slot = 1; incoming.Sequence = 101;
            host.HandlePlayerArmorDropUplink(PlayerArmorDropWire.Build(incoming, ProtocolRevision), source);
            Check(source.armorDropSequence == 100 && host.broadcasts.Count <= 1, "owner from connection is required");
            incoming.Slot = 2; incoming.Sequence = 1;
            host.HandlePlayerArmorDropUplink(PlayerArmorDropWire.Build(incoming, ProtocolRevision), new Peer { assignedSlot = 2 });
            Check(host.broadcasts.Count == 2, "fresh connection starts own sequence");
            EtgMultiplayerPlugin observer = Setup(3);
            Deliver(observer, Sample(2, 20, true));
            Check(SpawnManager.Debris.Count == 1 && SpawnManager.Prefabs[0]
                == ((PlayerController)BraveResources.Marine.GetComponent<PlayerController>()).lostAllArmorAltVfx,
                "observer uses exact alternate prefab without ghost");
            if (SpawnManager.Debris.Count == 1)
            {
                DebrisObject replayed = SpawnManager.Debris[0];
                Check(replayed.triggers == 1 && replayed.lastForce.x == 0f && replayed.lastForce.y == 0f
                    && replayed.lastForce.z == 0f && replayed.lastHeight == 0.5f && replayed.angularVelocity == 17.75f
                    && replayed.transform.position.x == 13.25f && replayed.transform.position.y == 27.75f
                    && replayed.transform.position.z == -0.125f, "replay exact pose height and transmitted spin");
            }
            Deliver(observer, Sample(2, 20, true)); Deliver(observer, Sample(2, 19, true));
            Check(SpawnManager.Debris.Count <= 1, "duplicate old relay no second object");
            Deliver(observer, Sample(3, 21, false));
            Check(observer.playerArmorDropSeenSequence == 21 && SpawnManager.Debris.Count <= 1,
                "own echo advances watermark without object");
            Deliver(observer, Sample(0, 22, false));
            Check(SpawnManager.Debris.Count == 2 && SpawnManager.Prefabs[1]
                == BraveResources.Marine.GetComponent<PlayerController>().lostAllArmorVFX,
                "new host event uses base resource");
            observer.hasPlayerArmorDropSequence = false;
            Check(SpawnManager.Debris.Count == 2, "reset never materializes history");
            Deliver(observer, Sample(0, 1, false));
            Check(SpawnManager.Debris.Count == 3, "new host baseline begins at actual next event");
        }
        public static int Main()
        {
            CodecCases(); CaptureCases(); RelayCases();
            Console.WriteLine("PLAYER-ARMOR-DROP checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
