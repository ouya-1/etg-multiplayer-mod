using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }

    public sealed class Transform { public Vector2 position; }
    public static class Time { public static float unscaledTime = 10f; }
}

public enum PlayerInputState { AllInput, NoMovement, NoInput }
public sealed class HealthHaver { public bool IsAlive = true; }
public sealed class PathMover { }

public sealed class SpeculativeRigidbody
{
    public readonly HashSet<SpeculativeRigidbody> Exceptions = new HashSet<SpeculativeRigidbody>();
    public Vector2 UnitBottomCenter;
    public Vector2 Velocity;
    public int Registers, Deregisters, Reinitializations;
    public void RegisterSpecificCollisionException(SpeculativeRigidbody other) { Registers++; Exceptions.Add(other); }
    public void DeregisterSpecificCollisionException(SpeculativeRigidbody other) { Deregisters++; Exceptions.Remove(other); }
    public void Reinitialize() { Reinitializations++; }
}

public sealed class PlayerController
{
    private PlayerInputState input = PlayerInputState.AllInput;
    public int AllInputWrites;
    public bool IsGhost, FallingProhibited, ZeroVelocityThisFrame;
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Transform transform = new Transform();
    public MineCartController currentMineCart;
    public PlayerInputState CurrentInputState
    {
        get { return input; }
        set { input = value; if (value == PlayerInputState.AllInput) AllInputWrites++; }
    }
}

public sealed class MineCartController
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public int Evacuations;
    public void EvacuateSpecificPlayer(PlayerController player, bool roll)
    {
        Evacuations++;
        throw new InvalidOperationException("Native evacuation is outside this fixture.");
    }
}

public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static partial void OnTeleportedObstacleReinitialized(SpeculativeRigidbody obstacle);
        private bool sessionStarted = true, IsClient, localDowned, settlementPending, settlementFinalized;
        private int mySlot;
        private MineCartHandle fixtureHandle;
        private bool allowLiveTick;
        private readonly List<string> tickEndpoints = new List<string>();
        private const int FixtureCartKey = 37;
        private static int checks, failures, unexpected, cases;

        private static int MineCartKey(MineCartController cart) { return FixtureCartKey; }
        private static void LogBoth(string message) { }
        private MineCartHandle FindMineCartHandle(int key, Vector2 position)
        {
            if (key != FixtureCartKey) throw new InvalidOperationException("Unexpected cart lookup.");
            return fixtureHandle;
        }
        private void TickLocalCartDriver(PlayerController player, int key, MineCartController cart, bool alive)
        {
            throw new InvalidOperationException("Driver simulation is outside this fixture.");
        }
        private void TickEndpoint(string name)
        {
            tickEndpoints.Add(name);
            if (!allowLiveTick) throw new InvalidOperationException("Unexpected tick endpoint: " + name);
        }
        private void PruneStaleCartTables() { TickEndpoint("prune"); }
        private void TickMineCartRequestRetry() { TickEndpoint("retry"); }
        private void TickHostMineCartAuthority() { TickEndpoint("authority"); }
        private void TickMineCartSeats() { TickEndpoint("seats"); }
        private void TickMineCartMirrors(float delta) { TickEndpoint("mirrors"); }
        private void LogCartAppearance() { TickEndpoint("appearance"); }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }

        private static void Run(string name, Action action)
        {
            cases++;
            int before = failures;
            try { action(); }
            catch (Exception error) { unexpected++; Console.WriteLine("UNEXPECTED " + name + " :: " + error); }
            Console.WriteLine("CASE " + name + " failures=" + (failures - before));
            GameManager.Instance = null;
        }

        private static EtgMultiplayerPlugin Pinned(int slot, out PlayerController player, out MineCartController cart)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.IsClient = slot > 0;
            plugin.mySlot = slot;
            player = new PlayerController();
            cart = new MineCartController();
            plugin.fixtureHandle = new MineCartHandle
            {
                key = FixtureCartKey, cart = cart, seat = new Transform { position = new Vector2(4f, 6f) }, verified = true
            };
            plugin.cartRiders[FixtureCartKey] = new List<int> { slot, slot == 0 ? 1 : 0 };
            plugin.cartDrivers[FixtureCartKey] = slot == 0 ? 1 : 0;
            plugin.cartAuthoritativePose[FixtureCartKey] = new Vector2(4f, 6f);
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            plugin.TickLocalMineCartRole(player);
            if (plugin.cartLocalRole != MineCartRolePassenger || plugin.cartLocalRoleCart != cart
                || !player.FallingProhibited || player.CurrentInputState != PlayerInputState.NoMovement
                || !player.specRigidbody.Exceptions.Contains(cart.specRigidbody)
                || !cart.specRigidbody.Exceptions.Contains(player.specRigidbody)
                || player.currentMineCart != null || plugin.cartPins != 1)
                throw new InvalidOperationException("Real Enter/Pin did not establish the non-native passenger precondition.");
            return plugin;
        }

        private void CheckReleased(PlayerController player, MineCartController cart, string name, bool alive)
        {
            Check(cartLocalRole == MineCartRoleNone && cartLocalRoleCart == null, name + "/role-cleared");
            Check(!cartLocalDriverNative && cartLocalDriverSince == 0f, name + "/driver-bookkeeping-cleared");
            Check(!player.FallingProhibited, name + "/falling-cleared");
            Check(!player.specRigidbody.Exceptions.Contains(cart.specRigidbody), name + "/player-exception-cleared");
            Check(!cart.specRigidbody.Exceptions.Contains(player.specRigidbody), name + "/cart-exception-cleared");
            Check(player.specRigidbody.Deregisters == 1 && cart.specRigidbody.Deregisters == 1, name + "/two-deregistrations");
            Check(player.CurrentInputState == (alive ? PlayerInputState.AllInput : PlayerInputState.NoInput), name + "/input-preserved");
            Check(player.AllInputWrites == (alive ? 1 : 0), name + "/all-input-writes");
            Check(cartPinsReleased == 1 && cartPins == 1, name + "/release-once");
            Check(cart.Evacuations == 0 && player.currentMineCart == null, name + "/no-native-evacuation");
        }

        private static void Death(int slot, bool ghost, int deathState)
        {
            string name = (ghost ? "ghost" : "death") + "-slot" + slot + "-state" + deathState;
            Run(name, delegate
            {
                PlayerController player;
                MineCartController cart;
                EtgMultiplayerPlugin plugin = Pinned(slot, out player, out cart);
                player.IsGhost = ghost;
                player.healthHaver.IsAlive = deathState == 1;
                plugin.localDowned = deathState != 0;
                if (deathState == 2) player.healthHaver = null;
                player.CurrentInputState = PlayerInputState.NoInput;
                plugin.allowLiveTick = !ghost;
                plugin.TickMineCart(0.016f);
                plugin.CheckReleased(player, cart, name, false);
                string expected = ghost ? "" : (slot == 0 ? "authority,seats,mirrors,appearance" : "prune,retry,seats,mirrors,appearance");
                Check(string.Join(",", plugin.tickEndpoints.ToArray()) == expected, name + "/tick-path");
                plugin.ReleaseLocalCartRole(player);
                plugin.CheckReleased(player, cart, name + "-repeat", false);
                player.healthHaver = new HealthHaver();
                player.IsGhost = false;
                plugin.localDowned = false;
                plugin.ReleaseLocalCartRole(player);
                plugin.CheckReleased(player, cart, name + "-revived-no-role", false);
            });
        }

        private static void EarlyReturn(string name, int slot, bool activeSession, int assignedSlot)
        {
            Run(name, delegate
            {
                PlayerController player;
                MineCartController cart;
                EtgMultiplayerPlugin plugin = Pinned(slot, out player, out cart);
                player.IsGhost = true;
                player.healthHaver.IsAlive = false;
                player.CurrentInputState = PlayerInputState.NoInput;
                plugin.sessionStarted = activeSession;
                plugin.mySlot = assignedSlot;
                plugin.TickMineCart(0.016f);
                Check(plugin.cartLocalRole == MineCartRolePassenger && plugin.cartLocalRoleCart == cart, name + "/role-untouched");
                Check(player.FallingProhibited && player.specRigidbody.Exceptions.Contains(cart.specRigidbody)
                    && cart.specRigidbody.Exceptions.Contains(player.specRigidbody), name + "/pin-untouched");
                Check(player.specRigidbody.Deregisters == 0 && cart.specRigidbody.Deregisters == 0
                    && plugin.cartPinsReleased == 0, name + "/no-release");
                Check(player.CurrentInputState == PlayerInputState.NoInput && player.AllInputWrites == 0, name + "/input-untouched");
                Check(plugin.tickEndpoints.Count == 0, name + "/no-endpoint");
            });
        }

        public static int Main()
        {
            for (int slot = 0; slot < 4; slot++)
            {
                for (int state = 0; state < 3; state++) Death(slot, true, state);
                for (int state = 0; state < 2; state++) Death(slot, false, state);
            }
            EarlyReturn("no-session-host", 0, false, 0);
            EarlyReturn("no-session-client", 1, false, 1);
            EarlyReturn("unassigned-slot", 1, true, 0);
            EarlyReturn("negative-slot", 1, true, -1);
            foreach (bool missingManager in new[] { false, true })
            {
                Run("null-player-manager-" + missingManager, delegate
                {
                    PlayerController player;
                    MineCartController cart;
                    EtgMultiplayerPlugin plugin = Pinned(1, out player, out cart);
                    if (missingManager) GameManager.Instance = null;
                    else GameManager.Instance.PrimaryPlayer = null;
                    plugin.TickMineCart(0.016f);
                    Check(plugin.cartLocalRole == MineCartRoleNone && plugin.cartLocalRoleCart == null, "null-player/role-cleared");
                    Check(plugin.cartPinsReleased == 1 && plugin.tickEndpoints.Count == 0, "null-player/release-only");
                    Check(player.FallingProhibited && player.specRigidbody.Exceptions.Contains(cart.specRigidbody)
                        && cart.specRigidbody.Exceptions.Contains(player.specRigidbody), "null-player/unavailable-body-not-recovered");
                    Check(player.AllInputWrites == 0 && cart.Evacuations == 0, "null-player/no-input-or-native-write");
                    plugin.ReleaseLocalCartRole(null);
                    Check(plugin.cartPinsReleased == 1, "null-player/repeat");
                });
            }
            Run("role-none", delegate
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                PlayerController player = new PlayerController { IsGhost = true, FallingProhibited = true };
                player.CurrentInputState = PlayerInputState.NoInput;
                GameManager.Instance = new GameManager { PrimaryPlayer = player };
                plugin.TickMineCart(0.016f);
                plugin.ReleaseLocalCartRole(player);
                Check(player.FallingProhibited && player.CurrentInputState == PlayerInputState.NoInput, "role-none/foreign-state-untouched");
                Check(player.AllInputWrites == 0 && player.specRigidbody.Deregisters == 0 && plugin.cartPinsReleased == 0, "role-none/no-side-effects");
                Check(plugin.tickEndpoints.Count == 0, "role-none/no-endpoints");
            });
            for (int slot = 0; slot < 4; slot++)
            {
                int passengerSlot = slot;
                Run("alive-passenger-slot" + slot, delegate
                {
                    PlayerController player;
                    MineCartController cart;
                    EtgMultiplayerPlugin plugin = Pinned(passengerSlot, out player, out cart);
                    plugin.allowLiveTick = true;
                    player.specRigidbody.Velocity = new Vector2(3f, 5f);
                    plugin.TickMineCart(0.016f);
                    Check(player.FallingProhibited && player.CurrentInputState == PlayerInputState.NoMovement, "alive/pinned");
                    Check(player.ZeroVelocityThisFrame && player.specRigidbody.Velocity.sqrMagnitude == 0, "alive/velocity-zero");
                    Check(player.specRigidbody.Exceptions.Contains(cart.specRigidbody)
                        && cart.specRigidbody.Exceptions.Contains(player.specRigidbody), "alive/both-exceptions-retained");
                    Check(plugin.cartPins == 1 && plugin.cartPinsReleased == 0
                        && player.specRigidbody.Registers == 1 && cart.specRigidbody.Registers == 1, "alive/no-reentry");
                    plugin.ReleaseLocalCartRole(player);
                    plugin.CheckReleased(player, cart, "alive-release", true);
                    plugin.ReleaseLocalCartRole(player);
                    plugin.CheckReleased(player, cart, "alive-release-repeat", true);
                });
            }
            foreach (bool finalized in new[] { false, true })
            {
                Run("settlement-dead-" + finalized, delegate
                {
                    PlayerController player;
                    MineCartController cart;
                    EtgMultiplayerPlugin plugin = Pinned(1, out player, out cart);
                    plugin.settlementPending = !finalized;
                    plugin.settlementFinalized = finalized;
                    player.healthHaver.IsAlive = false;
                    player.CurrentInputState = PlayerInputState.NoInput;
                    plugin.TickMineCart(0.016f);
                    plugin.CheckReleased(player, cart, "settlement", false);
                    Check(plugin.tickEndpoints.Count == 0, "settlement/no-endpoints");
                });
            }
            Run("ghost-driver-native-owned", delegate
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                MineCartController cart = new MineCartController();
                PlayerController player = new PlayerController { IsGhost = true, currentMineCart = cart };
                player.healthHaver.IsAlive = false;
                player.CurrentInputState = PlayerInputState.NoInput;
                plugin.cartLocalRole = MineCartRoleDriver;
                plugin.cartLocalRoleCart = cart;
                plugin.cartLocalDriverNative = true;
                plugin.cartLocalDriverSince = 3f;
                GameManager.Instance = new GameManager { PrimaryPlayer = player };
                plugin.TickMineCart(0.016f);
                Check(plugin.cartLocalRole == MineCartRoleNone && plugin.cartLocalRoleCart == null
                    && !plugin.cartLocalDriverNative && plugin.cartLocalDriverSince == 0, "ghost-driver/role-cleared");
                Check(cart.Evacuations == 0 && player.currentMineCart == cart, "ghost-driver/native-owns-evacuation");
                Check(player.AllInputWrites == 0 && player.CurrentInputState == PlayerInputState.NoInput, "ghost-driver/input-preserved");
            });
            Console.WriteLine("SUMMARY cases=" + cases + " checks=" + checks + " failures=" + failures + " unexpected=" + unexpected);
            return unexpected > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
