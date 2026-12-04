namespace UnityEngine
{
    using EtgMultiplayer;

    internal static class Object
    {
        public static void Destroy(GameObject obj) { obj.DestroyCount++; }
    }

    internal struct Vector2
    {
        public float x;
        public RoomHandler room;
        public Vector2 XY() { return this; }
        public RoomHandler GetAbsoluteRoom() { return room; }
    }

    internal class WaitForSeconds
    {
        public readonly float seconds;
        public WaitForSeconds(float seconds) { this.seconds = seconds; }
    }
}

namespace EtgMultiplayer
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Reflection;
    using UnityEngine;

    internal sealed class HarmonyMethod
    {
        internal readonly MethodInfo Method;
        internal HarmonyMethod(Type type, string name)
        {
            Method = type.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
    internal sealed class Harmony
    {
        internal readonly Dictionary<MethodInfo, MethodInfo> Prefixes = new Dictionary<MethodInfo, MethodInfo>();
        internal readonly Dictionary<MethodInfo, MethodInfo> Postfixes = new Dictionary<MethodInfo, MethodInfo>();
        internal void Patch(MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            if (prefix != null) Prefixes.Add(target, prefix.Method);
            if (postfix != null) Postfixes.Add(target, postfix.Method);
        }
    }
    internal class Transform { public Vector2 position; }
    internal class GameObject
    {
        public readonly Transform transform = new Transform();
        public object component;
        public int DestroyCount;
        public T GetComponent<T>() where T : class { return component as T; }
    }
    internal class ProximityMine
    {
        private IEnumerator Start() { yield break; }
        private void Update() { }
    }
    internal class Decoy
    {
        private IEnumerator Start() { yield break; }
        private void OnBreak() { }
    }
    internal class PlayerController { }
    internal class GameManager
    {
        public static readonly GameManager Instance = new GameManager();
        public static bool HasInstance { get { return true; } }
        public readonly PlayerController PrimaryPlayer = new PlayerController();
        public readonly Dungeon Dungeon = new Dungeon();
    }
    internal class Dungeon { public int BossMasteryTokenItemId = 42; }
    internal class PickupState { public int pickupId; }
    internal class PickupObject { }
    internal class RewardPedestal { public readonly GameObject gameObject = new GameObject(); }
    internal class RoomHandler
    {
        public RewardPedestal Registered;
        public void DeregisterInteractable(RewardPedestal pedestal)
        {
            if (pedestal != Registered || pedestal.gameObject.DestroyCount != 0)
                throw new InvalidOperationException("deregister the live native pedestal before destruction");
            Registered = null;
        }
    }
    internal class Sprite { public Vector2 WorldCenter; }
    internal class RemoteMineController
    {
        public readonly GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
        public Sprite sprite;
        public int Detonations;
    }
    internal class RemoteMineItem
    {
        private RemoteMineController m_extantEffect;
        public int PickupObjectId = 12, SpriteId;
        public bool Active;

        public void Arm(RemoteMineController mine)
        {
            m_extantEffect = mine;
            Active = true;
            SpriteId = 2;
        }

        public void NativeDoActiveEffect()
        {
            if (m_extantEffect != null)
            {
                m_extantEffect.Detonations++;
                m_extantEffect = null;
            }
            SpriteId = 1;
            Active = false;
        }
    }
    internal class SpawnObjectPlayerItem
    {
        public GameObject spawnedPlayerObject;
        public float tossForce;
        public int PickupObjectId = 13;
        private void DoSpawn(PlayerController player, float force) { }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true;
        private IEnumerator landing;
        private GameObject observedSpawn;
        private int sends, sentItem;
        private byte sentAction;
        private float sentX;

        private sealed class RainbowLootGroup { }
        private sealed class BossFlawlessRoomState { public readonly bool[] participated = new bool[MaxPeers + 1]; }
        private readonly Dictionary<RoomHandler, BossFlawlessRoomState> bossFlawlessRooms = new Dictionary<RoomHandler, BossFlawlessRoomState>();
        private readonly int[] attempts = new int[MaxPeers + 1];
        private readonly Guid[] owners = { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        private readonly List<PersonalLootTemplate> personalLootTemplates = new List<PersonalLootTemplate>();
        private int personalLootBackfilled;

        private Guid ParticipantForSlot(int slot) { return owners[slot]; }

        private void MaterializePersonalLoot(PersonalLootTemplate template, int slot)
        {
            attempts[slot]++;
            if (MaterializePersonalLootMasteryPrefix(this, template, slot)) template.materializedOwners.Add(owners[slot]);
        }

        private void StartCoroutine(IEnumerator routine)
        {
            Check(routine.MoveNext() && ((WaitForSeconds)routine.Current).seconds == 0.25f, "toss leaves time for native landing physics");
            landing = routine;
        }

        private void SendCustomEnvironmentTrapRequest(int item, Vector2 position, byte action)
        {
            Check(observedSpawn.DestroyCount == 0, "request precedes destruction of the local object");
            sends++;
            sentItem = item;
            sentX = position.x;
            sentAction = action;
        }

        private static void Check(bool condition, string failure)
        {
            if (!condition) throw new Exception(failure);
        }

        private static void CheckTrapBinding(Dictionary<MethodInfo, MethodInfo> bindings,
            Type targetType, string targetName, Type[] argumentTypes, string patchName)
        {
            MethodInfo target = AccessTools.Method(targetType, targetName, argumentTypes);
            MethodInfo patch;
            Check(target != null && bindings.TryGetValue(target, out patch) && patch != null
                && patch.DeclaringType == typeof(EtgMultiplayerPlugin) && patch.Name == patchName,
                targetType.Name + "." + targetName + " is registered with " + patchName);
        }

        private static void TestMineAndDecoyHooks()
        {
            var harmony = new Harmony();
            InstallClientTrapFixtureHooks(harmony);
            CheckTrapBinding(harmony.Postfixes, typeof(SpawnObjectPlayerItem), "DoSpawn",
                new[] { typeof(PlayerController), typeof(float) }, "ClientSpawnObjectMineOrDecoyPostfix");
            CheckTrapBinding(harmony.Prefixes, typeof(ProximityMine), "Start", Type.EmptyTypes, "ClientMineOrDecoyStartPrefix");
            CheckTrapBinding(harmony.Prefixes, typeof(ProximityMine), "Update", Type.EmptyTypes, "ClientMineOrDecoyAuthorityPrefix");
            CheckTrapBinding(harmony.Prefixes, typeof(Decoy), "Start", Type.EmptyTypes, "ClientMineOrDecoyStartPrefix");
            CheckTrapBinding(harmony.Prefixes, typeof(Decoy), "OnBreak", Type.EmptyTypes, "ClientMineOrDecoyAuthorityPrefix");
            Console.WriteLine("PASS BUG-02 product installer registers the spawn postfix and all four mine/decoy prefixes");
        }

        private void TestRemoteMine()
        {
            var item = new RemoteMineItem();
            var primary = GameManager.Instance.PrimaryPlayer;
            for (int use = 0; use < 2; use++)
            {
                var mine = new RemoteMineController();
                mine.transform.position.x = 10 + use;
                if (use == 0) mine.sprite = new Sprite { WorldCenter = new Vector2 { x = 20 } };
                observedSpawn = mine.gameObject;
                item.Arm(mine);
                Check(ClientRemoteMineDetonatePrefix(item, primary), "remote mine must run native reset tail");
                item.NativeDoActiveEffect();
                Check(mine.Detonations == 0, "remote mine did not detonate locally");
                Check(!item.Active && item.SpriteId == 1 && mine.gameObject.DestroyCount == 1, "remote mine retires model and resets active state and sprite");
                Check(sends == use + 1 && sentItem == item.PickupObjectId && sentAction == 0xE0 && sentX == (use == 0 ? 20 : 11),
                    "remote mine sends one existing action at the correct position per use");
            }
            IsClient = false;
            var hostMine = new RemoteMineController();
            item.Arm(hostMine);
            Check(ClientRemoteMineDetonatePrefix(item, primary), "host remote mine runs native effect");
            item.NativeDoActiveEffect();
            Check(hostMine.Detonations == 1 && hostMine.gameObject.DestroyCount == 0 && sends == 2, "host remote mine remains native");
            Console.WriteLine("PASS BUG-01 remote mine suppresses native detonation but runs the reusable item reset tail");
        }

        private void TestMineAndDecoy()
        {
            IEnumerator start = null;
            Check(!ClientMineOrDecoyStartPrefix(ref start) && start != null && !start.MoveNext(), "suppressed Start supplies an empty enumerator");
            Check(!ClientMineOrDecoyAuthorityPrefix(), "client chase and break callbacks are suppressed");
            var primary = GameManager.Instance.PrimaryPlayer;
            var item = new SpawnObjectPlayerItem { tossForce = 1f };
            for (int scenario = 0; scenario < 3; scenario++)
            {
                var tossed = new GameObject { component = new ProximityMine() };
                observedSpawn = item.spawnedPlayerObject = tossed;
                ClientSpawnObjectMineOrDecoyPostfix(item, primary);
                Check(tossed.DestroyCount == 0 && sends == (scenario == 0 ? 0 : 1), "tossed mine survives until landing without sending early");
                IsClient = scenario != 1;
                sessionStarted = scenario != 2;
                tossed.transform.position.x = 17;
                Check(!landing.MoveNext() && tossed.DestroyCount == 1, "tossed mine is retired after landing or session loss");
                Check(sends == 1 && sentItem == item.PickupObjectId && sentAction == 0xE1 && sentX == 17, "only a live client sends the landed mine position");
                start = null;
                if (scenario != 0)
                    Check(ClientMineOrDecoyStartPrefix(ref start) && start == null && ClientMineOrDecoyAuthorityPrefix(), "host and inactive session keep native lifecycle");
                IsClient = sessionStarted = true;
            }

            var decoy = new GameObject { component = new Decoy() };
            observedSpawn = item.spawnedPlayerObject = decoy;
            ClientSpawnObjectMineOrDecoyPostfix(item, primary);
            Check(decoy.DestroyCount == 1 && sends == 2 && sentAction == 0xDF, "decoy sends and retires immediately even with toss force");
            var planted = new GameObject { component = new ProximityMine() };
            observedSpawn = item.spawnedPlayerObject = planted;
            item.tossForce = 0f;
            ClientSpawnObjectMineOrDecoyPostfix(item, primary);
            Check(planted.DestroyCount == 1 && sends == 3 && sentAction == 0xE1, "untossed mine sends and retires immediately");
            Console.WriteLine("PASS BUG-02 native trap lifecycle blocked; valid send and client object retirement for all paths");
        }

        private void TestMasteryPedestal()
        {
            var pedestal = new RewardPedestal();
            var room = new RoomHandler { Registered = pedestal };
            var template = new PersonalLootTemplate { token = "mastery", bossReward = true, pedestal = pedestal,
                position = new Vector2 { room = room }, state = new PickupState { pickupId = 42 } };
            bossFlawlessEligibilityByRoom[room] = new[] { false, false, true, false };
            Check(!MaterializePersonalLootMasteryPrefix(this, template, 1) && pedestal.gameObject.DestroyCount == 0 && room.Registered == pedestal,
                "denied remote does not retire the host pedestal");
            Check(!MaterializePersonalLootMasteryPrefix(this, template, 0), "damaged host cannot materialize the mastery pedestal");
            Check(room.Registered == null && pedestal.gameObject.DestroyCount == 1, "denied host deregisters and destroys the native pedestal");
            personalLootTemplates.Add(template);
            BackfillPersonalLootForLateJoins();
            BackfillPersonalLootForLateJoins();
            Check(personalLootBackfilled == 2 && attempts[0] == 0 && attempts[1] == 0 && attempts[2] == 1 && attempts[3] == 1,
                "backfill grants eligible owner once and never retries settled denials");
            Check(template.materializedOwners.SetEquals(owners) && pedestal.gameObject.DestroyCount == 1, "all known owners settle exactly once");

            var otherPedestal = new RewardPedestal();
            var otherRoom = new RoomHandler { Registered = otherPedestal };
            var other = new PersonalLootTemplate { token = "other", bossReward = true, pedestal = otherPedestal,
                position = new Vector2 { room = otherRoom }, state = new PickupState { pickupId = 41 } };
            Check(MaterializePersonalLootMasteryPrefix(this, other, 0) && otherRoom.Registered == otherPedestal,
                "ordinary boss reward remains native");
            bossFlawlessEligibilityByRoom[otherRoom] = new[] { true, false, false, false };
            other.state.pickupId = 42;
            Check(MaterializePersonalLootMasteryPrefix(this, other, 0) && otherPedestal.gameObject.DestroyCount == 0,
                "eligible host keeps the native mastery pedestal");

            var absent = new PersonalLootTemplate { token = "mastery", pedestal = otherPedestal };
            absent.state = new PickupState { pickupId = 42 };
            Check(!MaterializePersonalLootMasteryPrefix(this, absent, 0) && otherPedestal.gameObject.DestroyCount == 0,
                "absent room skips destruction");
            absent = new PersonalLootTemplate { token = "mastery", state = absent.state };
            Check(!MaterializePersonalLootMasteryPrefix(this, absent, 0) && absent.materializedOwners.Contains(owners[0]),
                "absent pedestal still settles denied host");
            owners[0] = Guid.Empty;
            var anonymous = new PersonalLootTemplate { token = "mastery", pedestal = otherPedestal, state = absent.state, position = other.position };
            Check(!MaterializePersonalLootMasteryPrefix(this, anonymous, 0) && anonymous.materializedOwners.Count == 0 && otherPedestal.gameObject.DestroyCount == 0,
                "empty owner neither settles nor retires the pedestal");
            Console.WriteLine("PASS BUG-22 denied mastery settles known owners and retires only the denied host pedestal");
        }

        public static void RunH1ItemsFixture()
        {
            TestMineAndDecoyHooks();
            (Instance = new EtgMultiplayerPlugin()).TestRemoteMine();
            (Instance = new EtgMultiplayerPlugin()).TestMineAndDecoy();
            (Instance = new EtgMultiplayerPlugin { IsClient = false }).TestMasteryPedestal();
        }
    }
}
