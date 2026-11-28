// Functional window for #1957. B operates its own InControl actions; A only observes.
using System;
using System.Collections;
using Dungeonator;
using InControl;
using UnityEngine;

public sealed partial class ShadowMatrixProbe
{
    private IEnumerator WalkToMenuTestEntrance(FoyerGungeonDoor door)
    {
        GameManager gm = GameManager.Instance;
        PlayerController walker = gm.PrimaryPlayer;
        DungeonData data = gm.Dungeon.data;
        Pathfinding.Pathfinder finder = Pathfinding.Pathfinder.Instance;
        // FoyerGate measures the player transform, not its hitbox center, against the door circle.
        Vector2 gate = (Vector2)InvokeStatic(productType.FullName, "FoyerAssemblyPoint", door);
        float radius = Convert.ToSingle(ReadStatic(productType, "ExitGateRadius"));
        Vector2 centerOffset = walker.CenterPosition - (Vector2)walker.transform.position;
        IntVector2 start = walker.CenterPosition.ToIntVector2(VectorConversions.Floor);
        IntVector2 doorCell = door.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor);
        RoomHandler home = data.GetAbsoluteRoomFromPosition(doorCell);
        Func<IntVector2, string> describe = delegate(IntVector2 c) {
            if (!data.CheckInBoundsAndValid(c)) return c + ":invalid";
            RoomHandler r = data.GetAbsoluteRoomFromPosition(c);
            return c + ":" + data[c].type + ":occ=" + data[c].isOccupied + ":room=" + (r == null ? "none" : r.GetRoomName())
                + ":node=" + (finder != null && finder.IsValidPathCell(c));
        };
        Note("foyer-origin", "root=" + walker.transform.position + " center=" + walker.CenterPosition + " foot=" + walker.specRigidbody.UnitBottomCenter
            + " start=" + describe(start) + " door=" + door.name + " at=" + door.specRigidbody.UnitCenter + " cell=" + describe(doorCell)
            + " gate=" + gate + " radius=" + radius + " input=" + walker.CurrentInputState + " maxSteps=" + Pathfinding.Pathfinder.MaxSteps
            + " shadows=" + ((IDictionary)Read(mod, "shadowPeers")).Count);
        Require(finder != null && finder.IsValidPathCell(start), "Setup: no native path node at player; see foyer-origin");
        foreach (IntVector2 step in new[] { IntVector2.Left, IntVector2.Right, IntVector2.Up, IntVector2.Down })
            Note("foyer-neighbor", describe(start + step));
        var ends = new System.Collections.Generic.List<IntVector2>();
        Vector2 centerGoal = gate + centerOffset;
        for (int x = Mathf.FloorToInt(centerGoal.x - radius); x <= Mathf.CeilToInt(centerGoal.x + radius); x++)
        for (int y = Mathf.FloorToInt(centerGoal.y - radius); y <= Mathf.CeilToInt(centerGoal.y + radius); y++)
        {
            IntVector2 cell = new IntVector2(x, y);
            if (!data.CheckInBoundsAndValid(cell) || data[cell].type != CellType.FLOOR || !finder.IsValidPathCell(cell)
                || (home != null && data.GetAbsoluteRoomFromPosition(cell) != home)) continue;
            if (Vector2.Distance(cell.ToCenterVector2(), centerGoal) < radius - 0.4f) ends.Add(cell);
        }
        ends.Sort(delegate(IntVector2 a, IntVector2 b) { return (a.ToCenterVector2() - walker.CenterPosition).sqrMagnitude.CompareTo(
            (b.ToCenterVector2() - walker.CenterPosition).sqrMagnitude); });
        Note("foyer-targets", "in-circle floor nodes=" + ends.Count);
        Pathfinding.Path path = null;
        int originalLimit = Pathfinding.Pathfinder.MaxSteps;
        // Same bounded synchronous cross-room query as RealPlayFullRun.FullRunFindPath. No yield or movement under this setting.
        try
        {
            Pathfinding.Pathfinder.MaxSteps = Math.Max(originalLimit, 512);
            foreach (bool allowOccupied in new[] { false, true })
            {
                foreach (IntVector2 end in ends)
                {
                    bool ok = finder.GetPath(start, end, out path, IntVector2.One, CellTypes.FLOOR, null, null, allowOccupied);
                    bool complete = ok && path != null && path.WillReachFinalGoal;
                    Note("foyer-path", "from=" + start + " to=" + describe(end) + " allowOccupied=" + allowOccupied + " maxSteps=" + Pathfinding.Pathfinder.MaxSteps
                        + " returned=" + ok + " complete=" + complete + " nodes=" + (path == null ? -1 : path.Count)
                        + " last=" + (path == null || path.Count == 0 ? "none" : path.Positions.Last.Value.ToString()));
                    if (complete) break;
                    path = null;
                }
                if (path != null) break;
            }
        }
        finally { Pathfinding.Pathfinder.MaxSteps = originalLimit; }
        Require(path != null, "Setup: no complete path to a walkable door-circle cell; see foyer-origin/targets/path");
        float deadline = Time.realtimeSinceStartup + 45f;
        walker.usingForcedInput = true;
        foreach (IntVector2 cell in path.Positions)
        {
            Vector2 point = Pathfinding.Pathfinder.GetClearanceOffset(cell, path.Clearance);
            while (gm.IsFoyer && !gm.IsLoadingLevel && Vector2.Distance(walker.CenterPosition, point) > 0.4f)
            {
                if (Time.realtimeSinceStartup >= deadline)
                    throw new TimeoutException("Setup: foyer walk stalled at " + walker.CenterPosition + " (root " + walker.transform.position
                        + ") toward " + describe(cell) + "; gate=" + gate + " input=" + walker.CurrentInputState + " override=" + walker.IsInputOverridden);
                walker.forcedInput = (point - walker.CenterPosition).normalized;
                yield return null;
            }
        }
        if (walker != null) { walker.forcedInput = Vector2.zero; walker.usingForcedInput = false; }
        if (gm.IsFoyer && !gm.IsLoadingLevel)
        {
            float distance = Vector2.Distance(walker.transform.position, gate);
            Note("foyer-arrival", "root=" + walker.transform.position + " center=" + walker.CenterPosition + " gateDistance=" + distance);
            Require(distance <= radius, "Setup: route ended outside the actual foyer assembly circle");
        }
    }

    private OneAxisInputControl menuAction;
    private bool menuDown, menuHold;
    private int menuShots;

    // Same per-action API as FourPlayerFoyerInteractionScenario; no global keyboard or direct UI calls.
    private void CommitMenuAction(ulong tick, float delta)
    {
        if (menuAction == null) return;
        menuAction.CommitWithState(menuDown, tick, delta);
        if (menuAction.WasPressed || menuAction.WasReleased)
            Note("action", "tick=" + tick + " down=" + menuAction.WasPressed + " up=" + menuAction.WasReleased);
        if (!menuDown) menuAction = null;
        else if (!menuHold) menuDown = false;
    }

    private void ObserveMenuShot(Projectile shot)
    {
        if (shot != null && shot.Owner == player)
        {
            menuShots++;
            Note("local-projectile", "player=" + player.GetInstanceID() + " gun=" + player.CurrentGun.PickupObjectId + " projectile=" + shot.GetInstanceID());
        }
    }

    private string MenuView()
    {
        if (GameManager.Instance.IsPaused) return "world-paused";
        bool map = Minimap.HasInstance && Minimap.Instance.IsFullscreen;
        dfPanel panel = GameUIRoot.Instance.PauseMenuPanel;
        bool pause = panel.IsVisible && panel.IsInteractive && dfGUIManager.GetModalControl() == panel;
        bool owns = Read(mod, "personalPausePlayer") as PlayerController == player && player.IsInputOverridden;
        AmmonomiconController book = AmmonomiconController.HasInstance ? AmmonomiconController.Instance : null;
        if (book != null && (book.IsOpening || book.IsClosing)) return "book-in-motion";
        if (book != null && book.IsOpen) return !map && !panel.IsVisible && owns ? "book" : "unexpected-book";
        if (pause && !map && owns) return "pause";
        if (!panel.IsVisible && !player.IsInputOverridden && !Convert.ToBoolean(Read(mod, "personalPauseActive")))
        {
            if (map && player.CurrentInputState == PlayerInputState.OnlyMovement) return "map";
            if (!map && player.CurrentInputState == PlayerInputState.AllInput) return "game";
        }
        return "other";
    }

    private IEnumerator RunMenuInput()
    {
        int seat = role == "B" ? 0 : 1;
        PlayerController shadow = null;
        yield return Wait("equipped remote shadow", delegate {
            object rig = ((IDictionary)Read(mod, "shadowPeers"))[seat];
            if (rig == null) return false;
            shadow = (PlayerController)Read(rig, "pc");
            Gun gun = (Gun)Read(rig, "activeGun");
            return shadow != null && gun != null && gun.CurrentOwner == shadow;
        }, 20f);
        Require(player.enabled && player != shadow && MenuView() == "game", "Setup: missing real local gameplay with shadow");
        PlayerInputState idleShadowInput = shadow.CurrentInputState;
        bool idleShadowOverride = shadow.IsInputOverridden, shadowAffected = false;
        Note("actors", "local=" + player.GetInstanceID() + " idx=" + player.PlayerIDX + " shadow=" + shadow.GetInstanceID() + " idx=" + shadow.PlayerIDX
            + " shadowInput=" + idleShadowInput + " shadowOverride=" + idleShadowOverride);
        GungeonActions actions = BraveInput.GetInstanceForPlayer(player.PlayerIDX).ActiveActions;
        InputManager.OnUpdate += CommitMenuAction;
        Gun localGun = player.CurrentGun;
        Require(localGun != null && localGun.CurrentOwner == player, "Missing locally owned gun for return-to-game control");
        localGun.PostProcessProjectile += ObserveMenuShot;
        yield return Barrier("menu-ready");
        foreach (string stage in new[] { "map", "map-back", "pause", "pause-back", "book", "book-back", "game-back", "fire" })
        {
            phase = stage;
            string expect = "game";
            if (role == "B")
            {
                if (stage == "map") { menuHold = true; menuAction = actions.MapAction; expect = "map"; }
                else if (stage == "map-back") { menuHold = false; } // release the same MapAction
                else if (stage == "book") { menuAction = actions.EquipmentMenuAction; expect = "book"; }
                else if (stage == "fire") menuAction = actions.ShootAction;
                else { menuAction = actions.PauseAction; if (stage == "pause" || stage == "book-back") expect = "pause"; }
                menuDown = stage != "map-back";
                Note("request", stage == "map-back" ? "release MapAction" : "press " + ((PlayerAction)menuAction).Name);
                float until = Time.realtimeSinceStartup + 8f;
                int before = menuShots;
                string last = null;
                while (true)
                {
                    string view = MenuView();
                    if (view != last) { Note("view", view); last = view; }
                    if (view == expect && (menuHold || menuAction == null) && (stage != "fire" || menuShots > before)) break;
                    if (Time.realtimeSinceStartup >= until)
                    {
                        CaptureShot("failed-" + stage + "-" + role + ".png");
                        yield return Hold(0.5f);
                        throw new InvalidOperationException("Input " + stage + ": observed " + last + ", expected " + expect + "; local shots=" + (menuShots - before));
                    }
                    yield return null;
                }
            }
            yield return Barrier(stage + "-reached");
            Require(shadow != null && shadow.gameObject.activeInHierarchy && MenuView() == expect,
                "Stage " + stage + " lost shadow or observed " + MenuView() + ", expected " + expect);
            shadowAffected |= shadow.CurrentInputState != idleShadowInput || shadow.IsInputOverridden != idleShadowOverride;
            Note("endpoint", "view=" + expect + " real=" + player.GetInstanceID() + " input=" + player.CurrentInputState
                + " shadow=" + shadow.GetInstanceID() + " input=" + shadow.CurrentInputState + " override=" + shadow.IsInputOverridden);
            CaptureShot("shot-" + stage + "-" + role + ".png");
            yield return new WaitForEndOfFrame();
            yield return null;
            yield return Barrier(stage + "-captured");
        }
        localGun.PostProcessProjectile -= ObserveMenuShot;
        InputManager.OnUpdate -= CommitMenuAction;
        Require(!shadowAffected, "Local menu operation changed the remote shadow's native input state; see endpoints");
    }
}
