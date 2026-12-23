using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Vanilla design (ElevatorDepartureController.OnElevatorTriggerEnter):
        // the elevator only departs once every living player stands on the
        // platform. This gate re-implements that check over the network roster
        // - native AllPlayers never contains networked players, so without the
        // gate the host alone would depart and drag everyone along. Branch
        // choice is which elevator the party gathers on; room-to-room movement
        // stays free and there is no vote, timeout or tie-break (friends only).
        private const float ExitGateRadius = 2.5f;
        private const float ExitControllerGateRadius = 3.5f;
        private const float ExitHintDistance = 12f;
        // #324: mirrors the freshness guard in TryCoopPosition (src/EtgMultiplayerLifecycle.cs:351).
        private const float ExitGatePositionFreshness = 1.5f;
        private static readonly FieldInfo ElevatorArrivalState = typeof(ElevatorDepartureController)
            .GetField("m_isArrived", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly List<ElevatorDepartureController> exitControllers =
            new List<ElevatorDepartureController>();
        // #324: a veto that persists across 2s scans is logged once (verdict change only);
        // real DoDeparture attempts (prefix) always log on first attempt and verdict changes,
        // while throttling identical repeated physics-frame collisions within 1.5s.
        private const float ExitGatePrefixThrottleSeconds = 1.5f;

        private sealed class ExitsState
        {
            internal readonly List<ExitController> cachedExitControllers =
                new List<ExitController>();
            internal ExitController armedExitController;
            internal bool exitControllerTriggered;
            internal Dungeon exitScanDungeon;
            internal float exitScanTimer;

            internal readonly Dictionary<int, string> exitGateLastVerdict = new Dictionary<int, string>();
            internal readonly Dictionary<int, string> exitGateLastPrefixVerdict = new Dictionary<int, string>();
            internal readonly Dictionary<int, float> exitGateLastPrefixAt = new Dictionary<int, float>();
            internal readonly Dictionary<int, int> exitGateLastTickSig = new Dictionary<int, int>();
            internal readonly Dictionary<int, bool> exitGateClientSkipLogged = new Dictionary<int, bool>();
            internal readonly Vector2[] exitObservedScratch = new Vector2[MaxPeers + 1];
            internal readonly bool[] exitBlockingScratch = new bool[MaxPeers + 1];
            internal bool exitScanDiagnosed;
        }

        private readonly ExitsState exitsState = new ExitsState();

        private void InstallExitGateHooks(Harmony harmony)
        {
            // explicit resolution + loud failure: GetMethod with default flags
            // only sees public members, and a silent null here disabled the
            // whole gate (v0.6.29 four-player regression).
            MethodInfo departure = typeof(ElevatorDepartureController).GetMethod("DoDeparture",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo prefix = typeof(EtgMultiplayerPlugin).GetMethod("ExitDeparturePrefix",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (departure == null || prefix == null)
            {
                string missing = departure == null ? "ElevatorDepartureController.DoDeparture" : "ExitDeparturePrefix";
                Log.LogError("Exit gate hook target missing: " + missing);
                return;
            }
            MethodInfo configured = typeof(ElevatorDepartureController).GetMethod("ConfigureOnPlacement",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            harmony.Patch(departure, prefix: new HarmonyMethod(prefix));
            if (configured != null)
                harmony.Patch(configured, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                    .GetMethod("ElevatorConfiguredPostfix", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)));
            MethodInfo exitCollision = typeof(ExitController).GetMethod("OnRigidbodyCollision",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (exitCollision != null)
                harmony.Patch(exitCollision, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                    .GetMethod("ExitControllerCollisionPrefix", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)));
            LogBoth("Exit gate hooks applied (elevator departs only when every player is on the platform).");
        }

        // placement happens during dungeon generation; this proves whether the
        // departure elevator was instantiated at all on a floor where the
        // active-object scan later comes up empty
        public static void ElevatorConfiguredPostfix(ElevatorDepartureController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.LogBoth("Elevator placed: " + __instance.name + " at "
                + (__instance.spawnTransform != null ? __instance.spawnTransform.position.ToString() : "null"));
        }

        // The vanilla platform trigger calls DoDeparture with no knowledge of
        // networked players; during a session the host may only depart once the
        // whole roster is on the platform, and clients never depart at all.
        public static bool ExitDeparturePrefix(ElevatorDepartureController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            plugin.LogExitGateClientSkip(__instance);
            if (plugin.IsClient) return false;
            bool allowed = plugin.EvaluateExitGate(__instance);
            plugin.LogExitGateDecision(__instance, allowed, "prefix");
            return allowed;
        }

        private static Vector2 ExitControllerCenter(ExitController exit)
        {
            if (exit == null) return Vector2.zero;
            SpeculativeRigidbody body = exit.GetComponentInChildren<SpeculativeRigidbody>();
            if (body != null) return body.UnitCenter;
            Vector3 pos = exit.transform.position;
            return new Vector2(
                pos.x + exit.wallClearanceXStart + exit.wallClearanceWidth * 0.5f,
                pos.y + exit.wallClearanceYStart + exit.wallClearanceHeight * 0.5f);
        }

        public static bool ExitControllerCollisionPrefix(ExitController __instance, CollisionData rigidbodyCollision)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || plugin.settlementPending || plugin.settlementFinalized
                || plugin.HostResumeRosterPending || plugin.exitsState.exitControllerTriggered)
            {
                return false;
            }
            PlayerController colliderPlayer = rigidbodyCollision != null && rigidbodyCollision.OtherRigidbody != null
                ? rigidbodyCollision.OtherRigidbody.GetComponent<PlayerController>() : null;
            if (colliderPlayer == null || colliderPlayer.IsGhost) return false;
            if (__instance == null) return false;
            Vector2[] observed = plugin.exitsState.exitObservedScratch;
            bool[] blocking = plugin.exitsState.exitBlockingScratch;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                bool connected;
                plugin.ExitObserveSlot(slot, out observed[slot], out blocking[slot], out connected);
                if (!connected) blocking[slot] = false;
            }
            if (!ExitGateSatisfied(ExitControllerCenter(__instance), observed, blocking, ExitControllerGateRadius))
            {
                plugin.exitsState.armedExitController = __instance;
                return false;
            }
            plugin.exitsState.armedExitController = null;
            plugin.exitsState.exitControllerTriggered = true;
            return true;
        }

        // Pure decision core: every blocking slot must stand within the radius.
        // Non-blocking slots (dead, ghost or disconnected) are ignored exactly
        // like the vanilla check ignores dead players, and a roster with no
        // blocking player at all fails closed - there is nobody left to depart.
        private static bool ExitGateSatisfied(Vector2 platform, Vector2[] observed, bool[] blocking, float radius)
        {
            if (observed == null || blocking == null || observed.Length != blocking.Length) return false;
            if (!IsFinite(platform.x) || !IsFinite(platform.y) || !IsFinite(radius) || radius <= 0f) return false;
            float radiusSquared = radius * radius;
            bool anyBlocking = false;
            for (int i = 0; i < observed.Length; i++)
            {
                if (!blocking[i]) continue;
                anyBlocking = true;
                if (!IsFinite(observed[i].x) || !IsFinite(observed[i].y)) return false;
                if ((observed[i] - platform).sqrMagnitude > radiusSquared) return false;
            }
            return anyBlocking;
        }

        private bool EvaluateExitGate(ElevatorDepartureController elevator)
        {
            GameManager gm = GameManager.Instance;
            if (elevator == null || gm == null || gm.IsLoadingLevel || gm.IsFoyer || gm.PrimaryPlayer == null
                || settlementPending || settlementFinalized || HostResumeRosterPending) return false;
            Vector2 platform = elevator.spawnTransform != null
                ? (Vector2)elevator.spawnTransform.position
                : (Vector2)elevator.transform.position;
            Vector2[] observed = exitsState.exitObservedScratch;
            bool[] blocking = exitsState.exitBlockingScratch;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                bool connected;
                ExitObserveSlot(slot, out observed[slot], out blocking[slot], out connected);
                if (!connected) blocking[slot] = false;
            }
            return ExitGateSatisfied(platform, observed, blocking, ExitGateRadius);
        }

        // #324: one receipt per gate decision, emitted only here and in TickExitGate. The verdict
        // token always copies the real gate result; the receipt may add mismatch=... when its own
        // re-computation disagrees, which is a marker for the next native window, never a criterion.
        private void LogExitGateDecision(ElevatorDepartureController elevator, bool gateOpen, string source)
        {
            if (!sessionStarted) return;
            try
            {
                ExitGateReceipt.Input input = CaptureExitGateInput(elevator);
                int id = elevator != null ? elevator.GetInstanceID() : 0;
                ExitGateReceipt.Verdict verdict = ExitGateReceipt.Classify(input,
                    gateOpen ? ExitGateReceipt.GateAllow : ExitGateReceipt.GateVeto, source);
                string last;
                if (source == "tick")
                {
                    if (exitsState.exitGateLastVerdict.TryGetValue(id, out last)
                        && string.Equals(last, verdict.VerdictToken, StringComparison.Ordinal)) return;
                    exitsState.exitGateLastVerdict[id] = verdict.VerdictToken;
                }
                else if (source == "prefix")
                {
                    float now = Time.unscaledTime;
                    float lastAt;
                    if (exitsState.exitGateLastPrefixVerdict.TryGetValue(id, out last)
                        && string.Equals(last, verdict.VerdictToken, StringComparison.Ordinal)
                        && exitsState.exitGateLastPrefixAt.TryGetValue(id, out lastAt)
                        && now < lastAt + ExitGatePrefixThrottleSeconds) return;
                    exitsState.exitGateLastPrefixVerdict[id] = verdict.VerdictToken;
                    exitsState.exitGateLastPrefixAt[id] = now;
                }
                LogBoth(verdict.EvalLine);
                if (verdict.BlockedLine != null) LogBoth(verdict.BlockedLine);
            }
            catch (Exception e)
            {
                // Logging must never change the gate result: leave one explicit trace, keep going.
                Log.LogWarning("Exit gate receipt unavailable: " + e.GetType().Name);
            }
        }

        // #324: the client prefix result is a role split, not a gate verdict (not part of the
        // closed reason set). Log it once per elevator so a window can tell "client never departs"
        // apart from "host gate vetoed".
        private void LogExitGateClientSkip(ElevatorDepartureController elevator)
        {
            if (!IsClient || elevator == null) return;
            try
            {
                int id = elevator.GetInstanceID();
                if (exitsState.exitGateClientSkipLogged.ContainsKey(id)) return;
                exitsState.exitGateClientSkipLogged[id] = true;
                LogBoth("Exit gate skip: role=client instance=" + elevator.name + "#"
                    + id.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception e)
            {
                Log.LogWarning("Exit gate skip receipt unavailable: " + e.GetType().Name);
            }
        }

        // #324: read-only capture for the receipt. It repeats the gate's inputs but never feeds
        // anything back into the decision; an unreadable value stays unreadable (see the receipt).
        private ExitGateReceipt.Input CaptureExitGateInput(ElevatorDepartureController elevator)
        {
            ExitGateReceipt.Input input = new ExitGateReceipt.Input();
            input.Arrived = ExitGateReceipt.ArrivedUnknown;
            if (elevator == null)
            {
                input.EarlyReason = ExitGateReceipt.ReasonElevatorMissing;
                return input;
            }
            input.Instance = elevator.name + "#" + elevator.GetInstanceID().ToString(CultureInfo.InvariantCulture);
            input.Arrived = ExitGateArrivedState(elevator);
            GameManager gm = GameManager.Instance;
            if (gm == null) { input.EarlyReason = ExitGateReceipt.ReasonGameMissing; return input; }
            if (gm.IsLoadingLevel) { input.EarlyReason = ExitGateReceipt.ReasonLoading; return input; }
            if (gm.IsFoyer) { input.EarlyReason = ExitGateReceipt.ReasonFoyer; return input; }
            if (gm.PrimaryPlayer == null) { input.EarlyReason = ExitGateReceipt.ReasonNoPrimaryPlayer; return input; }
            if (settlementPending) { input.EarlyReason = ExitGateReceipt.ReasonSettlementPending; return input; }
            if (settlementFinalized) { input.EarlyReason = ExitGateReceipt.ReasonSettlementFinalized; return input; }
            if (HostResumeRosterPending) { input.EarlyReason = ExitGateReceipt.ReasonHostResumePending; return input; }
            Vector2 platform;
            if (elevator.spawnTransform != null)
            {
                platform = (Vector2)elevator.spawnTransform.position;
                input.PlatformKnown = true;
            }
            else if (elevator.transform != null)
            {
                platform = (Vector2)elevator.transform.position;
                input.PlatformKnown = true;
            }
            else
            {
                platform = Vector2.zero;
                input.PlatformKnown = false;
            }
            input.PlatformX = platform.x;
            input.PlatformY = platform.y;
            input.RadiusKnown = true;
            input.Radius = ExitGateRadius;
            int slots = MaxPeers + 1;
            input.SlotCount = slots;
            input.RosterKnown = true;
            input.Connected = new bool[slots];
            input.Blocking = new bool[slots];
            input.PositionKnown = new bool[slots];
            input.PositionX = new float[slots];
            input.PositionY = new float[slots];
            input.PositionCause = new string[slots];
            input.HostSlot = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Vector2 point;
                bool blocking;
                bool connected;
                ExitObserveSlot(slot, out point, out blocking, out connected);
                input.Connected[slot] = connected;
                input.Blocking[slot] = blocking;
                bool readable = IsFinite(point.x) && IsFinite(point.y);
                input.PositionKnown[slot] = readable;
                if (readable)
                {
                    input.PositionX[slot] = point.x;
                    input.PositionY[slot] = point.y;
                }
                else
                {
                    input.PositionCause[slot] = ExitGatePositionCause(slot, connected, blocking);
                }
            }
            return input;
        }

        private static int ExitGateArrivedState(ElevatorDepartureController elevator)
        {
            if (elevator == null || ElevatorArrivalState == null) return ExitGateReceipt.ArrivedUnknown;
            try
            {
                object raw = ElevatorArrivalState.GetValue(elevator);
                if (raw == null) return ExitGateReceipt.ArrivedUnknown;
                Tribool state = (Tribool)raw;
                return state.value == 1 ? ExitGateReceipt.ArrivedTrue : ExitGateReceipt.ArrivedFalse;
            }
            catch (Exception)
            {
                return ExitGateReceipt.ArrivedUnknown;
            }
        }

        // #324: closed cause vocabulary for a blocking slot whose position is unreadable.
        // Mirrors TryCoopPosition (src/EtgMultiplayerLifecycle.cs:337-356) without touching it;
        // the offline gate asserts both guard lines are still there so this mirror cannot drift.
        private string ExitGatePositionCause(int slot, bool connected, bool blocking)
        {
            if (!connected || !blocking) return null;
            if (slot == (IsClient ? mySlot : 0))
            {
                PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                if (player == null) return ExitGateReceipt.CauseNoPlayer;
                if (player.specRigidbody == null) return ExitGateReceipt.CauseNoRigidbody;
                return null;
            }
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || remote == null) return ExitGateReceipt.CauseNoEntry;
            if (!remote.hasPos) return ExitGateReceipt.CauseNoPos;
            if (remote.floor != (IsClient ? myFloor : hostFloorCounter)) return ExitGateReceipt.CauseFloorMismatch;
            if (Time.unscaledTime - remote.lastPacketTime > ExitGatePositionFreshness) return ExitGateReceipt.CauseStale;
            return null;
        }

        // Observed hitbox centre of a roster slot, whether the slot counts for
        // the gate (alive and connected), and whether it is connected at all.
        private void ExitObserveSlot(int slot, out Vector2 point, out bool blocking, out bool connected)
        {
            connected = CoopSlotConnected(slot);
            blocking = connected && !IsCoopDown(slot);
            if (!TryCoopPosition(slot, out point))
                point = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        }

        private static bool ElevatorReady(ElevatorDepartureController elevator)
        {
            if (elevator == null || elevator.elevatorFloor != null && !elevator.elevatorFloor.activeSelf)
                return false;
            if (ElevatorArrivalState == null) return true;
            Tribool state = (Tribool)ElevatorArrivalState.GetValue(elevator);
            return state.value == 1;
        }

        private int ComputeExitTickSignature(ElevatorDepartureController elevator, bool gateOpen)
        {
            int sig = gateOpen ? 1 : 0;
            GameManager gm = GameManager.Instance;
            if (gm == null) return sig | (1 << 1);
            if (gm.IsLoadingLevel) sig |= (1 << 2);
            if (gm.IsFoyer) sig |= (1 << 3);
            if (gm.PrimaryPlayer == null) sig |= (1 << 4);
            if (settlementPending) sig |= (1 << 5);
            if (settlementFinalized) sig |= (1 << 6);
            if (HostResumeRosterPending) sig |= (1 << 7);
            Vector2 platform = elevator.spawnTransform != null
                ? (Vector2)elevator.spawnTransform.position
                : (Vector2)elevator.transform.position;
            float hintSq = ExitHintDistance * ExitHintDistance;
            float gateSq = ExitGateRadius * ExitGateRadius;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Vector2 point;
                bool blocking, connected;
                ExitObserveSlot(slot, out point, out blocking, out connected);
                int bits = connected ? 1 : 0;
                if (blocking)
                {
                    bits |= 2;
                    bool finite = IsFinite(point.x) && IsFinite(point.y);
                    if (!finite) bits |= 4;
                    else
                    {
                        float dSq = (point - platform).sqrMagnitude;
                        if (dSq > gateSq) bits |= 8;
                        if (slot == 0 && dSq > hintSq) sig |= (1 << 8);
                    }
                }
                sig |= bits << (9 + slot * 4);
            }
            return sig;
        }

        // Host side: as soon as the roster gathers on an arrived platform,
        // depart even if no fresh trigger event fires (players may already be
        // standing there when the elevator arrives, exactly the vanilla case
        // where nobody re-enters the trigger).
        private void TickExitGate(float dt)
        {
            if (!sessionStarted) return;
            exitsState.exitScanTimer -= dt;
            if (exitsState.exitScanTimer <= 0f)
            {
                exitsState.exitScanTimer = 2f;
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.Dungeon == null
                    || gm.Dungeon.data == null)
                {
                    exitControllers.Clear();
                    exitsState.cachedExitControllers.Clear();
                    exitsState.armedExitController = null;
                    exitsState.exitControllerTriggered = false;
                    exitsState.exitScanDungeon = null;
                }
                else if (gm.Dungeon != exitsState.exitScanDungeon || (exitControllers.Count == 0 && !exitsState.exitScanDiagnosed))
                {
                    // #2003: departure elevators are static floor placeables; scan once per floor
                    // instead of running Resources.FindObjectsOfTypeAll every 2s during combat.
                    if (gm.Dungeon != exitsState.exitScanDungeon)
                    {
                        exitsState.armedExitController = null;
                        exitsState.exitControllerTriggered = false;
                        exitsState.cachedExitControllers.Clear();
                        ExitController[] placedExits = Resources.FindObjectsOfTypeAll<ExitController>();
                        for (int i = 0; i < placedExits.Length; i++)
                        {
                            ExitController ec = placedExits[i];
                            if (ec != null && ec.gameObject.scene.IsValid())
                                exitsState.cachedExitControllers.Add(ec);
                        }
                    }
                    exitControllers.Clear();
                    ElevatorDepartureController[] placed = Resources.FindObjectsOfTypeAll<ElevatorDepartureController>();
                    for (int i = 0; i < placed.Length; i++)
                    {
                        ElevatorDepartureController controller = placed[i];
                        if (controller != null && controller.gameObject.scene.IsValid()
                            && controller.spawnTransform != null)
                            exitControllers.Add(controller);
                    }
                    exitsState.exitScanDungeon = gm.Dungeon;
                    if (exitControllers.Count == 0 && !exitsState.exitScanDiagnosed)
                    {
                        exitsState.exitScanDiagnosed = true;
                        LogBoth("Exit scan found no placed departure controllers; grid="
                            + gm.Dungeon.data.Width + "x" + gm.Dungeon.data.Height);
                    }
                }
            }
            if (IsClient || !hosting) return;
            for (int i = 0; i < exitControllers.Count; i++)
            {
                ElevatorDepartureController elevator = exitControllers[i];
                if (elevator == null || elevator.spawnTransform == null) continue;
                if (!elevator.gameObject.activeInHierarchy)
                {
                    // someone standing at a sleeping platform needs the vanilla
                    // room awake so the elevator can arrive and fire at all
                    if (AnyBlockingPlayerNear(elevator.spawnTransform.position, ExitGateRadius + 4f))
                        WakeElevatorRoom(elevator);
                    continue;
                }
                if (ElevatorArrivalState != null)
                {
                    Tribool arrived = (Tribool)ElevatorArrivalState.GetValue(elevator);
                    if (arrived.value == 0)
                    {
                        Vector2 arrivalPoint = elevator.spawnTransform != null
                            ? (Vector2)elevator.spawnTransform.position
                            : (Vector2)elevator.transform.position;
                        if (AnyBlockingPlayerNear(arrivalPoint, 8f))
                            elevator.DoArrival();
                    }
                }
                if (!ElevatorReady(elevator)) continue;
                bool gateOpen = EvaluateExitGate(elevator);
                int id = elevator.GetInstanceID();
                int sig = ComputeExitTickSignature(elevator, gateOpen);
                int prevSig;
                if (!exitsState.exitGateLastTickSig.TryGetValue(id, out prevSig) || prevSig != sig)
                {
                    exitsState.exitGateLastTickSig[id] = sig;
                    LogExitGateDecision(elevator, gateOpen, "tick");
                }
                if (gateOpen)
                {
                    LogBoth("Exit gate open: every player is on the platform at "
                        + elevator.spawnTransform.position + "; departing.");
                    elevator.DoDeparture();
                    break;
                }
            }
            if (!exitsState.exitControllerTriggered && exitsState.armedExitController != null)
            {
                if (!exitsState.armedExitController.gameObject.activeInHierarchy)
                {
                    exitsState.armedExitController = null;
                }
                else
                {
                    GameManager exitGm = GameManager.HasInstance ? GameManager.Instance : null;
                    if (exitGm != null && !exitGm.IsFoyer && !exitGm.IsLoadingLevel
                        && !settlementPending && !settlementFinalized && !HostResumeRosterPending)
                    {
                        Vector2 center = ExitControllerCenter(exitsState.armedExitController);
                        Vector2[] observed = exitsState.exitObservedScratch;
                        bool[] blocking = exitsState.exitBlockingScratch;
                        for (int slot = 0; slot <= MaxPeers; slot++)
                        {
                            bool connected;
                            ExitObserveSlot(slot, out observed[slot], out blocking[slot], out connected);
                            if (!connected) blocking[slot] = false;
                        }
                        float disarmRadius = ExitControllerGateRadius + 1f;
                        float disarmRadiusSq = disarmRadius * disarmRadius;
                        if (blocking[0] && (!IsFinite(observed[0].x) || !IsFinite(observed[0].y)
                            || (observed[0] - center).sqrMagnitude > disarmRadiusSq))
                        {
                            exitsState.armedExitController = null;
                        }
                        else if (ExitGateSatisfied(center, observed, blocking, ExitControllerGateRadius))
                        {
                            exitsState.armedExitController = null;
                            exitsState.exitControllerTriggered = true;
                            LogBoth("ExitController gate open: every player gathered at " + center + "; loading next level.");
                            if (Pixelator.HasInstance && Pixelator.Instance != null)
                                Pixelator.Instance.FadeToBlack(0.5f);
                            exitGm.DelayedLoadNextLevel(0.5f);
                        }
                    }
                }
            }
            if (!exitsState.exitControllerTriggered && exitsState.cachedExitControllers.Count > 0)
            {
                GameManager exitGm = GameManager.HasInstance ? GameManager.Instance : null;
                if (exitGm != null && !exitGm.IsFoyer && !exitGm.IsLoadingLevel
                    && !settlementPending && !settlementFinalized && !HostResumeRosterPending)
                {
                    Vector2[] observed = exitsState.exitObservedScratch;
                    bool[] blocking = exitsState.exitBlockingScratch;
                    for (int slot = 0; slot <= MaxPeers; slot++)
                    {
                        bool connected;
                        ExitObserveSlot(slot, out observed[slot], out blocking[slot], out connected);
                        if (!connected) blocking[slot] = false;
                    }
                    if (!blocking[0])
                    {
                        for (int i = 0; i < exitsState.cachedExitControllers.Count; i++)
                        {
                            ExitController ec = exitsState.cachedExitControllers[i];
                            if (ec == null || !ec.gameObject.activeInHierarchy) continue;
                            Vector2 center = ExitControllerCenter(ec);
                            if (ExitGateSatisfied(center, observed, blocking, ExitControllerGateRadius))
                            {
                                exitsState.armedExitController = null;
                                exitsState.exitControllerTriggered = true;
                                LogBoth("ExitController gate open (host ghost): every living player gathered at "
                                    + center + "; loading next level.");
                                if (Pixelator.HasInstance && Pixelator.Instance != null)
                                    Pixelator.Instance.FadeToBlack(0.5f);
                                exitGm.DelayedLoadNextLevel(0.5f);
                                break;
                            }
                        }
                    }
                }
            }
        }

        private bool AnyBlockingPlayerNear(Vector2 platform, float radius)
        {
            float squared = radius * radius;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Vector2 point;
                bool blocking;
                bool connected;
                ExitObserveSlot(slot, out point, out blocking, out connected);
                if (blocking && (point - platform).sqrMagnitude <= squared) return true;
            }
            return false;
        }

        // Vanilla room wake-up path: rooms sleep until a player enters them, so
        // a roster member at the platform uses the room's own SetRoomActive
        // before the elevator can arrive or depart.
        private void WakeElevatorRoom(ElevatorDepartureController elevator)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || elevator.spawnTransform == null) return;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(elevator.spawnTransform.position.x),
                Mathf.FloorToInt(elevator.spawnTransform.position.y));
            RoomHandler room = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
            if (room != null && room.SetRoomActive(true))
                LogBoth("Woke sleeping elevator room " + room.GetRoomName() + " for departure checks.");
            Transform node = elevator.transform;
            while (node != null && !node.gameObject.activeSelf)
            {
                node.gameObject.SetActive(true);
                node = node.parent;
            }
        }

        // Online players cannot see each other's screens, so a blocked elevator
        // needs a visible reason: how many of the required players are on it.
        private void DrawExitGateHint()
        {
            if (!sessionStarted || exitControllers.Count == 0) return;
            // P5-27：世界点提示框随 HudScale() 缩放（偏移 -56/-46、框 112x22、字号 11 全部乘系数）。
            float scale = HudScale();
            GameManager gm = GameManager.Instance;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (gm == null || local == null || gm.IsLoadingLevel || gm.IsFoyer) return;
            Vector2 localPoint = local.specRigidbody != null
                ? local.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                : (Vector2)local.transform.position;
            for (int i = 0; i < exitControllers.Count; i++)
            {
                ElevatorDepartureController elevator = exitControllers[i];
                if (elevator == null || elevator.spawnTransform == null) continue;
                Vector2 platform = elevator.spawnTransform.position;
                if ((platform - localPoint).sqrMagnitude > ExitHintDistance * ExitHintDistance) continue;
                int present = 0;
                int required = 0;
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    Vector2 point;
                    bool blocking;
                    bool connected;
                    ExitObserveSlot(slot, out point, out blocking, out connected);
                    if (!blocking) continue;
                    required++;
                    if ((point - platform).sqrMagnitude <= ExitGateRadius * ExitGateRadius) present++;
                }
                if (required == 0 || present >= required) continue;
                Vector3 screen = gm.MainCameraController.Camera.WorldToScreenPoint(platform);
                if (screen.z < 0f || screen.x < 0f || screen.x > Screen.width
                    || screen.y < 0f || screen.y > Screen.height) continue;
                UiSkin.DrawTip(new Rect(screen.x - 56f * scale, Screen.height - screen.y - 46f * scale,
                    112f * scale, 22f * scale),
                    MenuText("ELEVATOR " + present + "/" + required, "电梯待全员就位 " + present + "/" + required),
                    Mathf.Max(11, Mathf.RoundToInt(11f * scale)));
                return;
            }
        }

        private void ClearExitState()
        {
            exitControllers.Clear();
            exitsState.cachedExitControllers.Clear();
            exitsState.armedExitController = null;
            exitsState.exitControllerTriggered = false;
            exitsState.exitScanDungeon = null;
            exitsState.exitScanTimer = 0f;
            exitsState.exitScanDiagnosed = false;
            exitsState.exitGateLastVerdict.Clear();
            exitsState.exitGateLastPrefixVerdict.Clear();
            exitsState.exitGateLastPrefixAt.Clear();
            exitsState.exitGateLastTickSig.Clear();
            exitsState.exitGateClientSkipLogged.Clear();
        }
    }

    // <EXIT-GATE-RECEIPT-BEGIN>
    // #324: Unity-free receipt core. The offline gate extracts this exact byte region and
    // compiles it alone (csc -langversion:5), so it must not reference UnityEngine, Dungeonator,
    // Harmony or any plugin member. It only explains a gate result that EvaluateExitGate already
    // produced; it never decides whether the elevator departs.
    internal static class ExitGateReceipt
    {
        internal const string ReasonBlockedPlayers = "blocked-players";
        internal const string ReasonRosterIncomplete = "roster-incomplete";
        internal const string ReasonMissingRoster = "readings-missing:roster";
        internal const string ReasonMissingPlatform = "readings-missing:platform";
        internal const string ReasonMissingRadius = "readings-missing:radius";
        internal const string ReasonMissingPosition = "readings-missing:position";
        internal const string ReasonPlatformDistance = "platform-dist";
        internal const string ReasonElevatorMissing = "gate-unavailable:elevator-missing";
        internal const string ReasonGameMissing = "gate-unavailable:game-missing";
        internal const string ReasonLoading = "gate-unavailable:loading";
        internal const string ReasonFoyer = "gate-unavailable:foyer";
        internal const string ReasonNoPrimaryPlayer = "gate-unavailable:no-primary-player";
        internal const string ReasonSettlementPending = "gate-unavailable:settlement-pending";
        internal const string ReasonSettlementFinalized = "gate-unavailable:settlement-finalized";
        internal const string ReasonHostResumePending = "gate-unavailable:host-resume-pending";

        internal const string CauseNoPlayer = "no-player";
        internal const string CauseNoRigidbody = "no-rigidbody";
        internal const string CauseNoEntry = "no-entry";
        internal const string CauseNoPos = "no-pos";
        internal const string CauseFloorMismatch = "floor-mismatch";
        internal const string CauseStale = "stale";

        internal const string UnknownReason = "unobserved(reason:unknown)";
        internal const string MissingInstance = "unobserved(input-missing:instance)";
        internal const string MissingArrived = "unobserved(input-missing:m_isArrived)";
        internal const string MissingRoster = "unobserved(input-missing:roster)";
        internal const string MissingPlatform = "unobserved(input-missing:platform)";
        internal const string MissingPositions = "unobserved(input-missing:positions)";
        internal const string MissingPositionEntry = "unobserved(input-missing:position)";
        internal const string MissingDistances = "unobserved(input-missing:distances)";
        internal const string MissingCause = "unobserved(input-missing:cause)";
        internal const string MissingHostPosition = "unobserved(input-missing:host-position)";
        internal const string MissingSource = "unobserved(input-missing:source)";

        internal const int ArrivedUnknown = 0;
        internal const int ArrivedTrue = 1;
        internal const int ArrivedFalse = 2;
        internal const int GateAllow = 0;
        internal const int GateVeto = 1;
        internal const int ExpectedReasonCount = 15;

        // Mirrors EtgMultiplayerPlugin.ExitHintDistance (12f); the offline gate asserts both values.
        internal const float PlatformDistanceThreshold = 12f;

        // The ONLY reason list (closed set). ExpectedReasonCount is an independent constant on
        // purpose: deleting a reason must fail the drift assertion instead of shrinking the
        // denominator with the array.
        internal static readonly string[] Reasons = new string[]
        {
            ReasonBlockedPlayers, ReasonRosterIncomplete, ReasonMissingRoster, ReasonMissingPlatform,
            ReasonMissingRadius, ReasonMissingPosition, ReasonPlatformDistance,
            ReasonElevatorMissing, ReasonGameMissing, ReasonLoading, ReasonFoyer,
            ReasonNoPrimaryPlayer, ReasonSettlementPending, ReasonSettlementFinalized, ReasonHostResumePending
        };

        // Closed cause vocabulary for one blocking slot whose position is unreadable.
        internal static readonly string[] Causes = new string[]
        {
            CauseNoPlayer, CauseNoRigidbody, CauseNoEntry, CauseNoPos, CauseFloorMismatch, CauseStale
        };

        internal sealed class Input
        {
            internal string Instance;
            internal int Arrived;
            internal string EarlyReason;
            internal bool RosterKnown;
            internal int SlotCount;
            internal bool[] Connected;
            internal bool[] Blocking;
            internal bool[] PositionKnown;
            internal float[] PositionX;
            internal float[] PositionY;
            internal string[] PositionCause;
            internal bool PlatformKnown;
            internal float PlatformX;
            internal float PlatformY;
            internal bool RadiusKnown;
            internal float Radius;
            internal int HostSlot = -1;
        }

        internal sealed class Verdict
        {
            internal bool ProbeAllow;
            internal bool GateAllow;
            internal bool Mismatch;
            internal string Reason;
            internal string VerdictToken;
            internal string EvalLine;
            internal string BlockedLine;
            internal int BlockingCount;
            internal int ConnectedCount;
            internal bool HostDistanceKnown;
            internal float HostDistance;
        }

        internal static bool IsKnownReason(string reason)
        {
            return IndexOf(Reasons, reason) >= 0;
        }

        internal static bool IsKnownCause(string cause)
        {
            return IndexOf(Causes, cause) >= 0;
        }

        internal static string NormalizeReason(string reason)
        {
            return IsKnownReason(reason) ? reason : UnknownReason;
        }

        internal static string NormalizeCause(string cause)
        {
            return IsKnownCause(cause) ? cause : MissingCause;
        }

        internal static Verdict Classify(Input input, int gateResult, string source)
        {
            if (input == null) input = new Input();
            Verdict verdict = new Verdict();
            verdict.GateAllow = gateResult == GateAllow;
            int slots = input.SlotCount;
            if (slots < 0) slots = 0;
            bool rosterKnown = input.RosterKnown && input.Connected != null && input.Blocking != null
                && input.PositionKnown != null && input.PositionX != null && input.PositionY != null
                && input.Connected.Length == slots && input.Blocking.Length == slots
                && input.PositionKnown.Length == slots;
            bool platformKnown = input.PlatformKnown && IsFinite(input.PlatformX) && IsFinite(input.PlatformY);
            bool radiusKnown = input.RadiusKnown && IsFinite(input.Radius) && input.Radius > 0f;
            bool[] blocked = new bool[slots];
            bool[] missing = new bool[slots];
            float[] distance = new float[slots];
            bool anyBlocking = false;
            int firstKind = 0;
            if (input.EarlyReason == null && rosterKnown)
            {
                for (int i = 0; i < slots; i++)
                {
                    if (input.Connected[i]) verdict.ConnectedCount++;
                    if (!input.Blocking[i]) continue;
                    anyBlocking = true;
                    verdict.BlockingCount++;
                    if (!platformKnown || !radiusKnown) continue;
                    bool positionKnown = input.PositionKnown[i]
                        && IsFinite(input.PositionX[i]) && IsFinite(input.PositionY[i]);
                    if (!positionKnown)
                    {
                        missing[i] = true;
                        if (firstKind == 0) firstKind = 1;
                        continue;
                    }
                    float dx = input.PositionX[i] - input.PlatformX;
                    float dy = input.PositionY[i] - input.PlatformY;
                    float d = (float)System.Math.Sqrt((double)(dx * dx + dy * dy));
                    distance[i] = d;
                    if (d > input.Radius)
                    {
                        blocked[i] = true;
                        if (firstKind == 0) firstKind = 2;
                    }
                }
            }
            string reason;
            if (input.EarlyReason != null)
            {
                reason = NormalizeReason(input.EarlyReason);
            }
            else if (!rosterKnown)
            {
                reason = ReasonMissingRoster;
            }
            else if (!platformKnown)
            {
                reason = ReasonMissingPlatform;
            }
            else if (!radiusKnown)
            {
                reason = ReasonMissingRadius;
            }
            else if (firstKind == 1)
            {
                reason = ReasonMissingPosition;
            }
            else if (firstKind == 2)
            {
                int host = input.HostSlot;
                if (host >= 0 && host < slots && input.PositionKnown[host]
                    && IsFinite(input.PositionX[host]) && IsFinite(input.PositionY[host]))
                {
                    float hx = input.PositionX[host] - input.PlatformX;
                    float hy = input.PositionY[host] - input.PlatformY;
                    verdict.HostDistance = (float)System.Math.Sqrt((double)(hx * hx + hy * hy));
                    verdict.HostDistanceKnown = true;
                }
                reason = verdict.HostDistanceKnown && verdict.HostDistance > PlatformDistanceThreshold
                    ? ReasonPlatformDistance : ReasonBlockedPlayers;
            }
            else if (!anyBlocking)
            {
                reason = ReasonRosterIncomplete;
            }
            else
            {
                reason = null;
            }
            verdict.ProbeAllow = reason == null;
            verdict.Mismatch = verdict.ProbeAllow != verdict.GateAllow;
            verdict.Reason = reason;
            if (verdict.GateAllow)
            {
                verdict.VerdictToken = "allow";
            }
            else
            {
                verdict.Reason = reason == null ? UnknownReason : reason;
                verdict.VerdictToken = "veto:" + verdict.Reason;
            }
            string instanceToken = string.IsNullOrEmpty(input.Instance) ? MissingInstance : input.Instance;
            string arrivedToken = input.Arrived == ArrivedTrue ? "true"
                : input.Arrived == ArrivedFalse ? "false" : MissingArrived;
            string rosterToken = rosterKnown ? Count(verdict.BlockingCount) : MissingRoster;
            string connectedToken = rosterKnown ? Count(verdict.ConnectedCount) : MissingRoster;
            string platformToken = platformKnown
                ? "(" + FormatFloat(input.PlatformX) + "," + FormatFloat(input.PlatformY) + ")"
                : MissingPlatform;
            string distToken = MissingPositions;
            if (rosterKnown && platformKnown && radiusKnown)
            {
                string[] entries = new string[slots];
                int count = 0;
                for (int i = 0; i < slots; i++)
                {
                    if (!input.Blocking[i]) continue;
                    entries[count] = Count(i) + ":"
                        + (missing[i] ? MissingPositionEntry : FormatFloat(distance[i]));
                    count++;
                }
                distToken = Bracket(entries, count);
            }
            string blockedToken = MissingDistances;
            if (rosterKnown && platformKnown && radiusKnown)
            {
                string[] entries = new string[slots];
                int count = 0;
                for (int i = 0; i < slots; i++)
                {
                    if (!blocked[i]) continue;
                    entries[count] = Count(i) + ":" + FormatFloat(distance[i]);
                    count++;
                }
                blockedToken = Bracket(entries, count);
            }
            string missingToken = null;
            if (rosterKnown)
            {
                string[] entries = new string[slots];
                int count = 0;
                for (int i = 0; i < slots; i++)
                {
                    if (!missing[i]) continue;
                    string cause = input.PositionCause != null && i < input.PositionCause.Length
                        ? input.PositionCause[i] : null;
                    entries[count] = Count(i) + ":" + NormalizeCause(cause);
                    count++;
                }
                if (count > 0) missingToken = Bracket(entries, count);
            }
            string suffix = " source=" + (source == null ? MissingSource : source);
            if (verdict.Mismatch)
                suffix = suffix + " mismatch=" + (verdict.ProbeAllow ? "receipt-allow" : "receipt-veto");
            verdict.EvalLine = "Exit gate eval: instance=" + instanceToken + " arrived=" + arrivedToken
                + " verdict=" + verdict.VerdictToken + " roster=" + rosterToken
                + " connected=" + connectedToken + " platform=" + platformToken
                + " dist=" + distToken + (missingToken == null ? "" : " missing=" + missingToken)
                + suffix;
            if (!verdict.GateAllow)
            {
                string hostToken = "";
                if (firstKind == 2)
                    hostToken = " hostDist=" + (verdict.HostDistanceKnown
                        ? FormatFloat(verdict.HostDistance) : MissingHostPosition);
                verdict.BlockedLine = "Exit gate blocked: reason=" + verdict.Reason
                    + " roster=" + rosterToken + " platform=" + platformToken
                    + " blocked=" + blockedToken + " connected=" + connectedToken
                    + (missingToken == null ? "" : " missing=" + missingToken)
                    + hostToken + suffix;
            }
            return verdict;
        }

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal static string FormatFloat(float value)
        {
            return value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Count(int value)
        {
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Bracket(string[] entries, int count)
        {
            string text = "";
            for (int i = 0; i < count; i++)
            {
                if (i > 0) text = text + ",";
                text = text + entries[i];
            }
            return "[" + text + "]";
        }

        private static int IndexOf(string[] values, string value)
        {
            if (value == null) return -1;
            for (int i = 0; i < values.Length; i++)
            {
                if (string.Equals(values[i], value, System.StringComparison.Ordinal)) return i;
            }
            return -1;
        }
    }
    // <EXIT-GATE-RECEIPT-END>

}
