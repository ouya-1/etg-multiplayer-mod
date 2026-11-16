using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        { x = horizontal; y = vertical; z = depth; }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.room; }
    }
    public struct Color { }
    public sealed class Transform { public Vector3 position; }
}

namespace Dungeonator
{
    public sealed class RoomHandler { }
    public sealed class DungeonData { public readonly RoomHandler room = new RoomHandler(); }
    public sealed class Dungeon { public readonly DungeonData data = new DungeonData(); }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type owner, string name)
        {
            return owner.GetMethod(name, BindingFlags.Instance | BindingFlags.Static
                | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

public enum PlayableCharacters { Marine, Robot }

public sealed class HealthHaver
{
    public float CursedMaximum = 6f, Armor;
    public int FullHealCalls;
    public void FullHeal() { FullHealCalls++; }
}

public sealed class NativeYieldEndpoint : IEnumerator, IDisposable
{
    private readonly PlayerController owner;
    private readonly string stage;
    public readonly object YieldToken = new object();
    public int Moves, CompletedBodies, Disposals;

    public NativeYieldEndpoint(PlayerController owner, string stage)
    { this.owner = owner; this.stage = stage; }

    public object Current { get { return YieldToken; } }

    public bool MoveNext()
    {
        owner.ObserveScope();
        Moves++;
        if (Moves == 1) return true;
        if (owner.ThrowStage == stage) throw new InvalidOperationException("native-" + stage + "-failure");
        CompletedBodies++;
        return false;
    }

    public void Reset() { throw new NotSupportedException(); }
    public void Dispose() { owner.ObserveScope(); Disposals++; }
}

public sealed class PlayerController
{
    public readonly Transform transform = new Transform();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly List<IEnumerator> Scheduled = new List<IEnumerator>();
    public readonly List<bool> ScopeObservations = new List<bool>();
    public NativeYieldEndpoint ResurrectionEndpoint, LandingEndpoint;
    public IEnumerator ResurrectionWrapper;
    public PlayableCharacters characterIdentity = PlayableCharacters.Robot;
    public bool IsDarkSoulsHollow;
    public RoomHandler CurrentRoom;
    public string ThrowStage;
    public int ContinueCalls, LandingCalls, Reinitializations, Stops;

    public int GetInstanceID() { return 17; }
    public void Reinitialize() { Reinitializations++; }
    public void ForceChangeRoom(RoomHandler room) { CurrentRoom = room; }
    public void HandleDarkSoulsHollowTransition(bool hollow) { IsDarkSoulsHollow = hollow; }

    public void ObserveScope()
    {
        ScopeObservations.Add(ReferenceEquals(EtgMultiplayer.EtgMultiplayerPlugin.ObservedRevivingPlayer, this));
    }

    private void ContinueDarkSoulResetCoop()
    {
        ContinueCalls++;
        ObserveScope();
        ResurrectionEndpoint = new NativeYieldEndpoint(this, "resurrection");
        IEnumerator routine = ResurrectionEndpoint;
        EtgMultiplayer.EtgMultiplayerPlugin.GunSoulRecoveryResurrectionPostfix(this, ref routine);
        ResurrectionWrapper = routine;
        StartCoroutine(routine);
        healthHaver.FullHeal();
    }

    private IEnumerator HandleFallSpawn(float delay)
    {
        LandingCalls++;
        LandingEndpoint = new NativeYieldEndpoint(this, "landing");
        return LandingEndpoint;
    }

    public void StartCoroutine(IEnumerator routine)
    {
        Scheduled.Add(routine);
        if (!routine.MoveNext()) Scheduled.Remove(routine);
    }

    public void StopCoroutine(IEnumerator routine) { Stops++; Scheduled.Remove(routine); }

    public void Advance()
    {
        foreach (IEnumerator routine in new List<IEnumerator>(Scheduled))
            if (!routine.MoveNext()) Scheduled.Remove(routine);
    }
}

public sealed class MainCameraController
{
    public int Forces;
    public void ForceToPlayerPosition(PlayerController player) { Forces++; }
}

public sealed class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
    public readonly Dungeon Dungeon = new Dungeon();
    public readonly MainCameraController MainCameraController = new MainCameraController();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulRecovery
        {
            public int pendingCursedMaximum;
            public bool hollow;
            public uint personalSequence;
        }

        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private uint sessionEpoch = 7;
        private int myFloor = 3;
        private GunSoulRecoveryRevival gunSoulRecoveryRevival, startingGunSoulRecoveryRevival;
        private PlayerController cookieRevivingPlayer, coopProtectedPlayer;
        private int coopProtectedPlayerId;
        private bool coopSavedCollisions = true;
        private Color coopSavedColor;
        private object pendingTeleporterJournalPosition = new object();
        private uint sequenceValue = 4;
        private int sequenceWrites;
        private readonly List<string> errors = new List<string>();
        private readonly PlayerController previousScope = new PlayerController();

        private uint gunSoulPersonalSequence
        {
            get { return sequenceValue; }
            set { sequenceValue = value; sequenceWrites++; }
        }

        public static PlayerController ObservedRevivingPlayer { get { return Instance.cookieRevivingPlayer; } }

        private void ProtectForRecovery() { }
        private void RestoreCoopStatusLayer(PlayerController player) { }
        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool ownsSnapshot,
            bool damage, bool collisions, Color color, Action validate) { }
        private void SetRecoveryError(string error) { errors.Add(error); }
        private void RequireRecovery(bool condition, string message)
        { if (!condition) throw new InvalidDataException(message); }

        private static int cases, checks, failures, infrastructure;
        private static string activeCase;
        private sealed class AssertionFailure : Exception { }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + activeCase + " :: " + name);
            throw new AssertionFailure();
        }

        private static void Run(string name, Action<EtgMultiplayerPlugin> body)
        {
            cases++;
            activeCase = name;
            Console.WriteLine("CASE " + name);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            GameManager.Instance = new GameManager();
            plugin.cookieRevivingPlayer = plugin.previousScope;
            plugin.coopProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            plugin.coopProtectedPlayerId = plugin.coopProtectedPlayer.GetInstanceID();
            int failuresBefore = failures, errorsBefore = infrastructure, checksBefore = checks;
            try
            {
                body(plugin);
                if (checks == checksBefore) throw new InvalidOperationException("Scenario reached no assertion.");
            }
            catch (AssertionFailure) { }
            catch (Exception error)
            {
                infrastructure++;
                Console.WriteLine("ERROR " + name + " :: " + error);
            }
            finally
            {
                try { plugin.ClearGunSoulRecoveryRevival(); }
                catch (Exception error)
                {
                    infrastructure++;
                    Console.WriteLine("ERROR " + name + " :: cleanup " + error);
                }
            }
            if (failures == failuresBefore && infrastructure == errorsBefore) Console.WriteLine("PASS " + name);
        }

        private bool Prepare(GunSoulRecovery saved, uint requested, out uint applied)
        {
            return PrepareGunSoulRecoveryRevival(saved, 2, 3, requested,
                new Vector3(10.5f, 20.5f, -0.1f), out applied);
        }

        private static GunSoulRecovery Snapshot()
        { return new GunSoulRecovery { personalSequence = 4, pendingCursedMaximum = 2, hollow = true }; }

        private void CheckScopes(PlayerController player)
        {
            Check(player.ScopeObservations.Count > 0 && player.ScopeObservations.TrueForAll(value => value),
                "native move and dispose use the revival player scope");
            Check(ReferenceEquals(cookieRevivingPlayer, previousScope) && startingGunSoulRecoveryRevival == null,
                "native calls restore the previous scope");
        }

        private void StagedCompletion()
        {
            GunSoulRecovery saved = Snapshot();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            uint applied;
            bool ready = Prepare(saved, 5, out applied);
            Check(!ready && applied == 0 && sequenceWrites == 0 && sequenceValue == 4,
                "resurrection yield cannot commit");
            Check(gunSoulRecoveryRevival.resurrection != null
                && ReferenceEquals(player.ResurrectionWrapper, gunSoulRecoveryRevival.resurrection)
                && !ReferenceEquals(player.ResurrectionWrapper, player.ResurrectionEndpoint),
                "Continue uses the actual postfix wrapper");
            Check(!gunSoulRecoveryRevival.resurrection.completed && player.ResurrectionEndpoint.Moves == 1
                && ReferenceEquals(player.ResurrectionWrapper.Current, player.ResurrectionEndpoint.YieldToken)
                && player.LandingCalls == 0, "resurrection forwards its yield before landing starts");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && player.ContinueCalls == 1 && player.healthHaver.FullHealCalls == 1
                && player.ResurrectionEndpoint.Moves == 1, "pending resurrection does not restart native work");
            CheckScopes(player);

            player.Advance();
            Check(gunSoulRecoveryRevival.resurrection.completed && player.ResurrectionEndpoint.CompletedBodies == 1
                && player.ResurrectionEndpoint.Disposals == 1 && sequenceWrites == 0,
                "resurrection exhaustion alone does not commit");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && applied == 0 && sequenceWrites == 0 && sequenceValue == 4,
                "landing yield cannot commit");
            Check(gunSoulRecoveryRevival.landing != null && !gunSoulRecoveryRevival.landing.completed
                && player.LandingEndpoint.Moves == 1 && player.LandingCalls == 1
                && ReferenceEquals(gunSoulRecoveryRevival.landing.Current, player.LandingEndpoint.YieldToken),
                "landing wrapper forwards its native yield");
            Check(player.transform.position.x == 10.5f && player.transform.position.y == 20.5f
                && player.transform.position.z == -0.1f && player.CurrentRoom == GameManager.Instance.Dungeon.data.room
                && player.healthHaver.CursedMaximum == 2f && player.IsDarkSoulsHollow && player.healthHaver.Armor == 2f
                && pendingTeleporterJournalPosition == null, "helper installs the requested position cap hollow and robot armor");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && sequenceWrites == 0 && player.ContinueCalls == 1 && player.LandingCalls == 1,
                "pending landing does not restart native work");
            player.Advance();
            Check(gunSoulRecoveryRevival.landing.completed && player.LandingEndpoint.CompletedBodies == 1
                && player.LandingEndpoint.Disposals == 1 && sequenceWrites == 0,
                "landing exhaustion waits for the completion call");
            ready = Prepare(saved, 5, out applied);
            Check(ready && applied == 5 && sequenceValue == 5 && sequenceWrites == 1
                && gunSoulRecoveryRevival.completed, "both completed stages commit exactly once");
            for (int repeat = 0; repeat < 3; repeat++)
            {
                ready = Prepare(saved, 5, out applied);
                Check(ready && applied == 5 && sequenceWrites == 1 && player.ContinueCalls == 1
                    && player.LandingCalls == 1 && player.healthHaver.FullHealCalls == 1,
                    "completed calls preserve sequence and do not repeat native work");
            }
            Check(errors.Count == 0 && player.Scheduled.Count == 0, "successful completion has no error or pending routine");
            CheckScopes(player);
        }

        private void NativeFailure(string stage)
        {
            GunSoulRecovery saved = Snapshot();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.ThrowStage = stage;
            uint applied;
            Prepare(saved, 5, out applied);
            if (stage == "landing")
            {
                player.Advance();
                Prepare(saved, 5, out applied);
            }
            NativeYieldEndpoint endpoint = stage == "landing" ? player.LandingEndpoint : player.ResurrectionEndpoint;
            Check(endpoint != null && endpoint.Moves == 1, "failing stage reached its native yield");
            player.Advance();
            Check(endpoint.Moves == 2 && endpoint.CompletedBodies == 0 && endpoint.Disposals == 1
                && gunSoulRecoveryRevival.failed, "native exception fails and disposes the actual wrapper");
            bool ready = Prepare(saved, 5, out applied);
            Check(!ready && applied == 0 && sequenceWrites == 0 && sequenceValue == 4,
                "native exception cannot commit");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && player.ContinueCalls == 1 && player.LandingCalls == (stage == "landing" ? 1 : 0)
                && player.healthHaver.FullHealCalls == 1 && sequenceWrites == 0,
                "failed attempt does not retry native work");
            Check(errors.Count == 1 && errors[0].Contains("native-" + stage + "-failure")
                && player.Scheduled.Count == 0, "native exception remains visible without a scheduled routine");
            CheckScopes(player);
        }

        private void Retire(string identity, bool landing)
        {
            GunSoulRecovery saved = Snapshot();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            uint applied;
            Prepare(saved, 5, out applied);
            if (landing)
            {
                player.Advance();
                Prepare(saved, 5, out applied);
            }
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            NativeYieldEndpoint endpoint = landing ? player.LandingEndpoint : player.ResurrectionEndpoint;
            Check(endpoint != null && endpoint.Moves == 1, "retirement starts from a pending native yield");
            if (identity == "player") GameManager.Instance.PrimaryPlayer = new PlayerController();
            else sessionEpoch++;
            player.Advance();
            Check(attempt.failed && endpoint.Moves == 1 && endpoint.CompletedBodies == 0 && endpoint.Disposals == 1,
                "retired wrapper stops before another native move");
            Check(sequenceWrites == 0 && sequenceValue == 4 && player.Scheduled.Count == 0,
                "retired attempt cannot commit");
            ClearGunSoulRecoveryRevival();
            Check(gunSoulRecoveryRevival == null && endpoint.Disposals == 1 && player.ContinueCalls == 1,
                "retirement cleanup releases the attempt without replay");
            CheckScopes(player);
        }

        private void ClearPending(bool landing)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            uint applied;
            GunSoulRecovery saved = Snapshot();
            Prepare(saved, 5, out applied);
            if (landing)
            {
                player.Advance();
                Prepare(saved, 5, out applied);
            }
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            NativeYieldEndpoint endpoint = landing ? player.LandingEndpoint : player.ResurrectionEndpoint;
            ClearGunSoulRecoveryRevival();
            player.Advance();
            Check(gunSoulRecoveryRevival == null && attempt.failed && endpoint.Moves == 1
                && endpoint.Disposals == 1 && player.Scheduled.Count == 0 && sequenceWrites == 0,
                "clear cancels pending native work without committing");
            int stops = player.Stops;
            ClearGunSoulRecoveryRevival();
            Check(player.Stops == stops && endpoint.Disposals == 1, "clear is idempotent");
            CheckScopes(player);
        }

        private void SavedSequence(uint requested)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulRecovery saved = Snapshot();
            saved.personalSequence = sequenceValue = 5;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                uint applied;
                bool ready = Prepare(saved, requested, out applied);
                Check(ready && applied == 0 && sequenceValue == 5 && sequenceWrites == 0
                    && gunSoulRecoveryRevival == null && player.ContinueCalls == 0 && player.LandingCalls == 0
                    && player.healthHaver.FullHealCalls == 0 && player.Scheduled.Count == 0,
                    "saved personal sequence suppresses already committed native work");
            }
        }

        public static int Main()
        {
            Run("staged-completion", plugin => plugin.StagedCompletion());
            Run("resurrection-exception", plugin => plugin.NativeFailure("resurrection"));
            Run("landing-exception", plugin => plugin.NativeFailure("landing"));
            Run("player-retired-resurrection", plugin => plugin.Retire("player", false));
            Run("player-retired-landing", plugin => plugin.Retire("player", true));
            Run("epoch-retired-resurrection", plugin => plugin.Retire("epoch", false));
            Run("epoch-retired-landing", plugin => plugin.Retire("epoch", true));
            Run("clear-resurrection", plugin => plugin.ClearPending(false));
            Run("clear-landing", plugin => plugin.ClearPending(true));
            Run("saved-sequence-equal", plugin => plugin.SavedSequence(5));
            Run("saved-sequence-newer", plugin => plugin.SavedSequence(4));
            Console.WriteLine("GUNSOUL-REVIVAL cases=" + cases + " checks=" + checks
                + " failures=" + failures + " errors=" + infrastructure);
            return infrastructure != 0 || checks == 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
