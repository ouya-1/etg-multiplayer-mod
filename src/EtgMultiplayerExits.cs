using System;
using System.Collections.Generic;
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
        private const float ExitHintDistance = 12f;
        private static readonly FieldInfo ElevatorArrivalState = typeof(ElevatorDepartureController)
            .GetField("m_isArrived", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly List<ElevatorDepartureController> exitControllers =
            new List<ElevatorDepartureController>();
        private float exitScanTimer;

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
            if (plugin.IsClient) return false;
            return plugin.EvaluateExitGate(__instance);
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
            Vector2[] observed = new Vector2[MaxPeers + 1];
            bool[] blocking = new bool[MaxPeers + 1];
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                bool connected;
                ExitObserveSlot(slot, out observed[slot], out blocking[slot], out connected);
                if (!connected) blocking[slot] = false;
            }
            return ExitGateSatisfied(platform, observed, blocking, ExitGateRadius);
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
            if (ElevatorArrivalState == null) return true;
            Tribool state = (Tribool)ElevatorArrivalState.GetValue(elevator);
            return state.value == 1;
        }

        // Host side: as soon as the roster gathers on an arrived platform,
        // depart even if no fresh trigger event fires (players may already be
        // standing there when the elevator arrives, exactly the vanilla case
        // where nobody re-enters the trigger).
        private bool exitScanDiagnosed;

        private void TickExitGate(float dt)
        {
            if (!sessionStarted) return;
            exitScanTimer -= dt;
            if (exitScanTimer <= 0f)
            {
                exitScanTimer = 2f;
                exitControllers.Clear();
                GameManager gm = GameManager.Instance;
                if (gm != null && !gm.IsFoyer && !gm.IsLoadingLevel && gm.Dungeon != null
                    && gm.Dungeon.data != null)
                {
                    // Vanilla parks every room's contents under a Room_ object
                    // and only wakes it (SetRoomActive) when a player enters or
                    // the camera reaches it, so a placed elevator routinely
                    // lives in a sleeping room. FindObjectsOfType would miss
                    // it; enumerate placed scene instances instead.
                    ElevatorDepartureController[] placed = Resources.FindObjectsOfTypeAll<ElevatorDepartureController>();
                    for (int i = 0; i < placed.Length; i++)
                    {
                        ElevatorDepartureController controller = placed[i];
                        if (controller != null && controller.gameObject.scene.IsValid()
                            && controller.spawnTransform != null)
                            exitControllers.Add(controller);
                    }
                    if (exitControllers.Count == 0 && !exitScanDiagnosed)
                    {
                        exitScanDiagnosed = true;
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
                if (!ElevatorReady(elevator)) continue;
                if (EvaluateExitGate(elevator))
                {
                    LogBoth("Exit gate open: every player is on the platform at "
                        + elevator.spawnTransform.position + "; departing.");
                    elevator.DoDeparture();
                    break;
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
            exitScanTimer = 0f;
            exitScanDiagnosed = false;
        }
    }
}
