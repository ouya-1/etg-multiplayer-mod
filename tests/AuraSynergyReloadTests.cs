using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

// CLR boundaries for the game's unmodified AuraSynergyProcessor source. StartCoroutine
// runs only the first MoveNext; there is deliberately no Unity scheduler or network peer.
namespace UnityEngine
{
    public class Object { public static implicit operator bool(Object value) { return value != null; } }
    public class MonoBehaviour : Object
    {
        public Gun AttachedGun;
        public T GetComponent<T>() where T : class { return AttachedGun as T; }
        public void StartCoroutine(IEnumerator routine) { routine.MoveNext(); }
    }
    public struct Vector2 { public float x, y; }
}
public class LongNumericEnumAttribute : Attribute { }
public enum CustomSynergyType { Required }
public class GameActorHealthEffect { }
public class GameActorFreezeEffect { }
public class GameActorFireEffect { }
public class GameActorCharmEffect { }
public class GameActorSpeedEffect { }
public class BehaviorSpeculator : UnityEngine.Object
{
    public bool IsStunned;
    public void UpdateStun(float duration) { }
    public void Stun(float duration) { }
}
public class AIActor
{
    public BehaviorSpeculator behaviorSpeculator;
    public void ApplyEffect(object effect, float duration = 1f) { }
}
namespace Dungeonator
{
    public static class Dungeon { public static bool IsGenerating; }
    public class RoomHandler
    {
        public static int Applications;
        public void ApplyActionToNearbyEnemies(Vector2 pos, float radius, Action<AIActor, float> apply) { Applications++; }
    }
}
public static class BraveTime { public const float DeltaTime = 1f / 60f; }
public class Gun : UnityEngine.Object
{
    public int PickupObjectId;
    public bool IsReloading, enabled = true;
    public UnityEngine.Object CurrentOwner;
    public Action<PlayerController, Gun, bool> OnReloadPressed;
}
public class PlayerController : UnityEngine.Object
{
    public RoomHandler CurrentRoom = new RoomHandler();
    public Vector2 CenterPosition = new Vector2 { x = 17f, y = 23f };
    public bool Synergy = true;
    public bool HasActiveBonusSynergy(CustomSynergyType required) { return Synergy; }
}
public class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public PlayerController PrimaryPlayer;
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
        private bool IsClient = true, sessionStarted = true;
        private bool TransportReady = true, HasManualPeer = true;
        private uint environmentRequestCounter;
        private const uint Magic = 0x4D475445;
        private const byte mySlot = 1, ProtocolRevision = 255;
        private static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
        private static readonly List<byte[]> Dispatched = new List<byte[]>();
        private void DispatchEnvironmentRequest(byte[] packet, int id, uint txn) { Dispatched.Add(packet); }

        private static int cases, failures;
        private static void Press(string name, Gun gun, PlayerController source, bool manual, bool runs, bool sends)
        {
            int applied = RoomHandler.Applications, sent = Dispatched.Count;
            gun.OnReloadPressed(source, gun, manual);
            bool correct = RoomHandler.Applications - applied == (runs ? 1 : 0)
                && Dispatched.Count - sent == (sends ? 1 : 0);
            if (correct && sends)
            {
                byte[] packet = Dispatched[sent];
                correct = packet[24] == EnvironmentTrapRequest && packet[25] == EnvironmentTrap && packet[26] == 0xEB
                    && BitConverter.ToInt32(packet, 8) == gun.PickupObjectId
                    && BitConverter.ToSingle(packet, 16) == source.CenterPosition.x
                    && BitConverter.ToSingle(packet, 20) == source.CenterPosition.y;
            }
            cases++;
            if (!correct) failures++;
            Console.WriteLine("{0} {1} {2}: first-frame={3}, requests={4}", correct ? "PASS" : "FAIL", gun.PickupObjectId,
                name, RoomHandler.Applications - applied, Dispatched.Count - sent);
        }
        public static int Main()
        {
            InstallAura(new Harmony("test.etgm.reload-aura"));
            foreach (int id in new int[] { 387, 542 })
            {
                PlayerController player = new PlayerController();
                GameManager.Instance.PrimaryPlayer = player;
                Gun gun = new Gun { PickupObjectId = id, CurrentOwner = player };
                AuraSynergyProcessor aura = new AuraSynergyProcessor { AttachedGun = gun, TriggeredOnReload = true,
                    DoFreeze = id == 387, DoBurn = id == 542 };
                AccessTools.Method(typeof(AuraSynergyProcessor), "Awake").Invoke(aura, null);
                // Input fixture is the state AFTER Gun.Reload, not its return value:
                // a full clip stays idle; a second press during a reload can return false but still run the aura.
                Press("manual full clip, idle", gun, player, true, false, false);
                gun.IsReloading = true;
                Press("manual partially spent clip now reloading", gun, player, true, true, true);
                Press("repeat manual press during reload", gun, player, true, true, true);
                Press("automatic reload callback", gun, player, false, true, true);
                gun.enabled = false;
                Press("disabled gun", gun, player, true, false, false);
                gun.enabled = true;
                gun.CurrentOwner = null;
                Press("no gun owner", gun, player, true, false, false);
                gun.CurrentOwner = player;
                player.CurrentRoom = null;
                Press("no owner room", gun, player, true, false, false);
                player.CurrentRoom = new RoomHandler();
                Dungeon.IsGenerating = true;
                Press("dungeon generating", gun, player, true, false, false);
                Dungeon.IsGenerating = false;
                aura.HasOverrideDuration = true;
                aura.OverrideDuration = 0f;
                Press("override expired on entry", gun, player, true, false, false);
                aura.OverrideDuration = 0.01f;
                Press("positive override shorter than a frame", gun, player, true, true, true);
                player.Synergy = false;
                Press("required synergy absent", gun, player, true, false, false);
                player.Synergy = true;
                aura.TriggeredOnReload = false;
                Press("not triggered on reload", gun, player, true, false, false);
                aura.TriggeredOnReload = true;
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                Press("other local player", gun, player, true, true, false);
                GameManager.Instance.PrimaryPlayer = player;
                Instance.IsClient = false;
                Press("host native only", gun, player, true, true, false);
                Instance.IsClient = true;
                Instance.sessionStarted = false;
                Press("no session", gun, player, true, true, false);
                Instance.sessionStarted = true;
            }
            Console.WriteLine("AURA-RELOAD cases={0} failures={1}", cases, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
