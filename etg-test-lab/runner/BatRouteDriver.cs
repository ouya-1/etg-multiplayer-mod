using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class EtgLabDriver
{
    static Stack<IntVector2> BatRoute(Dungeon dungeon, Vector2 start)
    {
        var origin = start.ToIntVector2(VectorConversions.Floor);
        var pending = new Queue<IntVector2>();
        var parent = new Dictionary<IntVector2, IntVector2>();
        var steps = new[] { IntVector2.Right, IntVector2.Up, IntVector2.Left, IntVector2.Down };
        pending.Enqueue(origin);
        parent.Add(origin, origin);
        while (pending.Count != 0)
        {
            var at = pending.Dequeue();
            var room = dungeon.data[at].parentRoom;
            if (room != null && room != dungeon.data.Entrance && (at.ToCenterVector2() - start).sqrMagnitude >= 22 * 22
                && !dungeon.data[at].isExitCell && !dungeon.data[at].isDoorFrameCell)
            {
                var route = new Stack<IntVector2>();
                while (at != origin) { route.Push(at); at = parent[at]; }
                return route;
            }
            foreach (var step in steps)
            {
                var next = at + step;
                if (parent.ContainsKey(next) || !dungeon.data.CheckInBoundsAndValid(next)) continue;
                var cell = dungeon.data[next];
                if (cell.type != CellType.FLOOR || cell.containsTrap || cell.isOccludedByTopWall) continue;
                parent.Add(next, at);
                pending.Enqueue(next);
            }
        }
        throw new InvalidOperationException("No floor route beyond entrance");
    }

    IEnumerable WalkSplitRoute(PlayerController player, string route)
    {
        string traveler = route == "host-near" ? "host" : route;
        CheckSyn(traveler == "same" || traveler == "host" || traveler == "client", "Unknown bat route");
        var dungeon = GameManager.Instance.Dungeon;
        var entrance = dungeon.data.Entrance;
        sweepDeadline = SynNow + 40;
        while (player.IsInputOverridden || player.CurrentRoom != entrance) yield return null;
        foreach (object tick in RegressionBarrier("bat-ready")) yield return null;
        if (role == traveler)
        {
            var path = BatRoute(dungeon, player.CenterPosition);
            try
            {
                while (path.Count > 0)
                {
                    var destination = path.Peek().ToCenterVector2();
                    if (SynNow >= sweepDeadline - 18) throw new TimeoutException("Walk stalled at " + player.CenterPosition + " toward " + destination);
                    if ((destination - player.CenterPosition).sqrMagnitude < .16f) { path.Pop(); continue; }
                    Move(player, destination);
                    yield return null;
                }
            }
            finally { Release(); }
        }
        double settle = SynNow + 1;
        while (SynNow < settle) yield return null;
        RoomHandler local = player.CurrentRoom;
        CheckSyn(local != null && (local != entrance) == (role == traveler), "Wrong player room after walk");
        OwnFile("bat-pos-" + role, SSPosition(player.CenterPosition));
        foreach (object tick in RegressionBarrier("bat-positioned")) yield return null;
    }

    IEnumerator ObserveBatRoute(EtgMultiplayerPlugin mod, PlayerController player, string route)
    {
        foreach (object tick in WalkSplitRoute(player, route)) yield return null;
        var dungeon = GameManager.Instance.Dungeon;
        RoomHandler local = player.CurrentRoom;
        bool host = role == "host";
        Vector2 peer = SSParsePosition(PickupRead("bat-pos-" + (host ? "client" : "host")));
        var room = host ? dungeon.GetRoomFromPosition(peer.ToIntVector2(VectorConversions.Floor)) : local;
        CheckSyn(room != null && (room == local) == (!host || route == "same"), "Room mapping mismatch");
        var target = new RegressionTarget { guid = BullatGuid };
        bool nearClient = route == "host-near";
        foreach (object tick in BindRegressionTarget(mod, room, "bat-route", target,
            nearClient ? peer : player.CenterPosition, nearClient ? player.CenterPosition : peer, false)) yield return null;
        var states = (IDictionary)Member(mod, "enemyStates");
        var actor = target.actor;
        string fields = "{\"route\":" + Quote(route) + ",\"wire\":" + target.wire + ",\"object\":" + actor.GetInstanceID()
            + ",\"arena\":" + Quote(room.GetRoomName()) + ",\"arenaBase\":" + Quote(room.area.basePosition.ToString());
        var movement = host ? actor.behaviorSpeculator.MovementBehaviors.OfType<MoveErraticallyBehavior>().FirstOrDefault() : null;
        if (host) CheckSyn(movement != null, "Missing Bullat movement behavior");
        var viewport = HarmonyLib.AccessTools.Method(mod.GetType(), "TryRemoteViewport");
        string previousBounds = null;
        double end = SynNow + 5;
        while (SynNow < end && actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead)
        {
            object state = states[target.wire];
            if (state == null || !ReferenceEquals(Member(state, "actor"), actor)) break;
            var position = actor.transform.position;
            if (movement != null)
            {
                string bounds = ",\"min\":" + Quote(Member(movement, "m_cachedCameraBottomLeft").ToString())
                    + ",\"max\":" + Quote(Member(movement, "m_cachedCameraBottomRight").ToString());
                object[] query = { actor.TargetRigidbody, null };
                if ((bool)viewport.Invoke(mod, query))
                {
                    var view = (Rect)query[1];
                    bounds += ",\"expectedMin\":" + Quote(view.min.ToIntVector2(VectorConversions.Ceil).ToString())
                        + ",\"expectedMax\":" + Quote((view.max.ToIntVector2(VectorConversions.Floor) - IntVector2.One).ToString());
                }
                if (bounds != previousBounds)
                {
                    EmitEvent("bat_ai", fields + bounds + ",\"stayOnScreen\":" + SynBool(movement.StayOnScreen)
                        + ",\"areaSize\":" + Quote(room.area.dimensions.ToString())
                        + ",\"speed\":" + PickupNum(actor.MovementSpeed) + "}");
                    previousBounds = bounds;
                }
            }
            string ai = host ? ",\"engaged\":" + SynBool(actor.HasBeenEngaged)
                + ",\"preventMovement\":" + SynBool(actor.behaviorSpeculator.PreventMovement)
                + ",\"velocity\":" + PickupNum(actor.specRigidbody.Velocity.magnitude)
                + ",\"hasPath\":" + SynBool(actor.Path != null) + ",\"targetDistance\":"
                + (actor.TargetRigidbody == null ? "null" : PickupNum(Vector2.Distance(actor.TargetRigidbody.UnitCenter, position))) : "";
            var net = host ? new Vector2((short)Member(state, "hostSnapQuantX") / 16f, (short)Member(state, "hostSnapQuantY") / 16f)
                : (Vector2)(Vector3)Member(state, "net");
            RegressionBody(fields + ai + ",\"sample\":" + Member(state, "sampleSeq") + ",\"positionSeq\":" + Member(state, "positionSeq")
                + ",\"wireFrame\":" + Member(state, host ? "hostSnapFrame" : "frameIndex")
                + ",\"wireClip\":" + Member(state, host ? "hostSnapClip" : "clipIndex")
                + ",\"netX\":" + PickupNum(net.x) + ",\"netY\":" + PickupNum(net.y)
                + ",\"x\":" + PickupNum(position.x) + ",\"y\":" + PickupNum(position.y)
                + ",\"distance\":" + PickupNum(Vector2.Distance(player.CenterPosition, position))
                + ",\"sameRoom\":" + SynBool(player.CurrentRoom == room) + ",\"inView\":" + SynBool(actor.sprite.renderer.isVisible)
                + ",\"offscreenUpdate\":" + SynBool(actor.spriteAnimator.alwaysUpdateOffscreen)
                + ",\"scale\":" + PickupNum(actor.LocalTimeScale), actor.sprite, actor.spriteAnimator, null, "bat_route");
            yield return null;
        }
        foreach (object tick in RegressionBarrier("bat-finished")) yield return null;
    }
}
