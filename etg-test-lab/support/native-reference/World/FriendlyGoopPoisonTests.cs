using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mathf = System.Math;
using Vector2 = IntVector2;

// One row of cells with the same poison definition and different authors.
struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static IntVector2 operator /(IntVector2 point, int size) { return new IntVector2(point.x / size, point.y / size); }
    public IntVector2 ToIntVector2(VectorConversions conversion = VectorConversions.Floor) { return this; }
}
enum VectorConversions { Floor }
enum CoreDamageTypes { Poison }
static class BraveTime { public const float DeltaTime = 0.25f; }
class RoomHandler
{
    public List<DeadlyDeadlyGoopManager> RoomGoops = new List<DeadlyDeadlyGoopManager>();
    public RoomHandler data { get { return this; } }
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return this; }
}
class GameManager
{
    public static GameManager Instance = new GameManager();
    public RoomHandler Dungeon = new RoomHandler();
    public bool IsFoyer, IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}
class Body { public Vector2 UnitCenter; }
class ActorBase { public Body specRigidbody = new Body(); }
partial class GameActor : ActorBase
{
    protected GoopDefinition m_currentGoop;
    protected bool m_currentGoopFrozen;
    public bool IsFlying;
    public int speedApplied, speedRemoved;
    public void ApplyEffect(object effect) { speedApplied++; }
    public void RemoveEffect(object effect) { speedRemoved++; }
    public GameActor healthHaver { get { return this; } }
    public float GetDamageModifierForType(CoreDamageTypes type) { return 1f; }
}
class AIActor : GameActor { }
class Gun
{
    public string gunName;
    public static implicit operator bool(Gun gun) { return gun != null; }
}
partial class PlayerController : GameActor
{
    public static explicit operator bool(PlayerController player) { return player != null; }
    public bool IsGrounded = true, IsSlidingOverSurface;
    public Gun CurrentGun;
    public float CurrentPoisonMeterValue, CurrentDrainMeterValue;
    public PlayerController spriteAnimator { get { return this; } }
    public PlayerController inventory { get { return this; } }
    public void HandleAmmoDrain(float amount) { throw new NotSupportedException(); }
    public bool QueryGroundedFrame() { return IsGrounded; }
    public void IncreasePoison(float amount) { CurrentPoisonMeterValue += amount; }
    public GoopDefinition Tick(IntVector2 position)
    {
        specRigidbody.UnitCenter = position;
        HandleGoopChecks();
        LateUpdate();
        return m_currentGoop;
    }
}
class GoopDefinition
{
    public bool damagesPlayers = true, playerStepsChangeLifetime, DrainsAmmo;
    public bool AppliesSpeedModifier;
    public object SpeedModifierEffect = new object();
    public float delayBeforeDamageToPlayers = 1f, fadePeriod, playerStepsLifetime, PercentAmmoDrainPerSecond;
}
partial class DeadlyDeadlyGoopManager
{
    public const int GOOP_GRID_SIZE = 1;
    public static Dictionary<IntVector2, DeadlyDeadlyGoopManager> allGoopPositionMap = new Dictionary<IntVector2, DeadlyDeadlyGoopManager>();
    public class GoopPositionData
    {
        public bool eternal, lifespanOverridden, IsOnFire, IsElectrified;
        public float remainingLifespan = 10f, remainingFireTimer;
    }
    public GoopDefinition goopDefinition = new GoopDefinition();
    public Dictionary<IntVector2, GoopPositionData> m_goopedCells = new Dictionary<IntVector2, GoopPositionData>();
    public Dictionary<GameActor, float> m_containedActors = new Dictionary<GameActor, float>();
    public bool IsPositionFrozen(Vector2 point) { return false; }
    void DoTimelessGoopEffect(GameActor actor, IntVector2 cell) { }
    public int damageCalls;
    void DoGoopEffect(GameActor actor, IntVector2 cell) { damageCalls++; }
}
namespace EtgMultiplayer
{
    partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance;
        const int MaxPeers = 4;
        int mySlot = 1;
        bool hosting, sessionStarted = true, goopNativeInstalling, applyingNetworkGoop;
        byte lobbyRules;
        EtgMultiplayerPlugin goopState { get { return this; } }
        static bool GoopCellAuthorityHost(EtgMultiplayerPlugin plugin) { return plugin.hosting; }
        void NoteGoopUnjournaledMutation(DeadlyDeadlyGoopManager manager) { throw new NotSupportedException(); }
        static int failures;

        void Expect(PlayerController player, float expected, string step)
        {
            if (player.CurrentPoisonMeterValue == expected) return;
            failures++;
            Console.WriteLine("FAIL {0} {1}: expected {2}, got {3}", hosting ? "host" : "client", step, expected, player.CurrentPoisonMeterValue);
        }

        void ExerciseExpiry(DeadlyDeadlyGoopManager pool, IntVector2 cell, IntVector2 next, string source)
        {
            var player = GameManager.Instance.PrimaryPlayer = new PlayerController();
            string label = (hosting ? "host " : "client ") + source;
            if (player.Tick(cell) != pool.goopDefinition || player.speedApplied != 1)
                throw new Exception(label + " missing initial contact");

            // Replay can exhaust the timer before native LateUpdate removes the cell.
            pool.m_goopedCells[cell].remainingLifespan = 0f;
            player.CurrentPoisonMeterValue = 1f;
            int damageBefore = pool.damageCalls;
            if (player.Tick(cell) != null || pool.m_containedActors.ContainsKey(player) || player.speedRemoved != 1)
            {
                failures++;
                Console.WriteLine("FAIL {0} expired: contained={1}, speed removals={2}", label,
                    pool.m_containedActors.ContainsKey(player), player.speedRemoved);
            }
            if (player.Tick(cell) != null || player.speedRemoved > 1 || pool.damageCalls != damageBefore)
                throw new Exception(label + " repeated exit or damage on expired cell");
            if (player.Tick(next) != pool.goopDefinition || player.speedApplied != 2)
            {
                failures++;
                Console.WriteLine("FAIL {0} re-entry: speed applications={1}", label, player.speedApplied);
            }
            pool.m_goopedCells[cell].remainingLifespan = 10f;
        }

        void Exercise()
        {
            Instance = this;
            var game = GameManager.Instance = new GameManager();
            var player = game.PrimaryPlayer = new PlayerController();
            var pool = new DeadlyDeadlyGoopManager();
            game.Dungeon.RoomGoops.Add(pool);
            var hostile = new IntVector2(1, 1);
            var friendly = new IntVector2(2, 1);
            foreach (var cell in new[] { hostile, friendly })
            {
                pool.m_goopedCells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData();
                DeadlyDeadlyGoopManager.allGoopPositionMap[cell] = pool;
            }
            friendlyGoopCells[pool] = new HashSet<IntVector2> { friendly };
            player.Tick(hostile);
            Expect(player, 0.25f, "enemy poison");
            if (player.Tick(friendly) != pool.goopDefinition || !pool.m_containedActors.ContainsKey(player))
                throw new Exception("friendly contact lost");
            Expect(player, 0.125f, "friendly decay");
            player.Tick(friendly);
            Expect(player, 0f, "friendly recovery");
            player.Tick(hostile);
            Expect(player, 0.25f, "enemy re-entry");
            // Native poison checks the threshold before adding this tick's dose.
            for (int i = 0; i < 3; i++) player.Tick(hostile);
            if (pool.damageCalls != 0)
            {
                failures++;
                Console.WriteLine("FAIL {0} premature poison damage on fourth enemy tick", hosting ? "host" : "client");
            }
            player.Tick(hostile);
            if (pool.damageCalls != 1) throw new Exception("expected poison damage on fifth enemy tick");
            player.CurrentPoisonMeterValue = 0.5f;
            player.IsGrounded = false;
            player.Tick(friendly);
            Expect(player, 0.375f, "airborne single decay");
            player.IsGrounded = true;
            lobbyRules = FoyerLobbyRules.RuleFriendlyGoopDamage;
            player.Tick(friendly);
            Expect(player, 0.625f, "friendly fire enabled");
            lobbyRules = 0;
            if (player.Tick(new IntVector2(3, 1)) != null || pool.m_containedActors.ContainsKey(player))
                throw new Exception("native exit lost");
            Expect(player, 0.5f, "dry ground");
            sessionStarted = false;
            player.Tick(friendly);
            Expect(player, 0.75f, "offline");

            sessionStarted = true;
            pool.goopDefinition.AppliesSpeedModifier = true;
            ExerciseExpiry(pool, hostile, friendly, "hostile");
            ExerciseExpiry(pool, friendly, hostile, "friendly");
        }

        public static int Run()
        {
            var harmony = new Harmony("test.goop.poison");
            harmony.Patch(AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "ProcessGameActor"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GoopProcessActorPrefix"));
            new EtgMultiplayerPlugin().InstallMeterHook(harmony);
            new EtgMultiplayerPlugin { hosting = true }.Exercise();
            new EtgMultiplayerPlugin { hosting = false }.Exercise();
            Console.WriteLine("Friendly poison host/client failures={0}", failures);
            return failures;
        }
    }
    class Entry
    {
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string file = Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
            try { return EtgMultiplayerPlugin.Run(); }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
