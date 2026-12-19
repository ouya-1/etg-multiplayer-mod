using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private readonly Dictionary<OccupiedCells, string> obstacleOrigins = new Dictionary<OccupiedCells, string>();
    private readonly Dictionary<OccupiedCells, int> obstacleFailures = new Dictionary<OccupiedCells, int>();
    private static readonly FieldInfo ObstacleBody = AccessTools.Field(typeof(OccupiedCells), "m_specRigidbody");
    private static readonly FieldInfo ObstacleCollider = AccessTools.Field(typeof(OccupiedCells), "m_pixelCollider");
    private static readonly FieldInfo ObstacleRoom = AccessTools.Field(typeof(OccupiedCells), "m_cachedRoom");
    private static readonly FieldInfo ObstacleCustom = AccessTools.Field(typeof(OccupiedCells), "m_usesCustom");
    private static readonly FieldInfo ObstacleBase = AccessTools.Field(typeof(OccupiedCells), "m_customBasePosition");
    private static readonly FieldInfo ObstacleSize = AccessTools.Field(typeof(OccupiedCells), "m_customDimensions");
    private bool obstacleTraceFailed;

    private void InstallProbeObstacleTrace(Harmony harmony)
    {
        if (ObstacleBody == null || ObstacleCollider == null || ObstacleRoom == null || ObstacleCustom == null
            || ObstacleBase == null || ObstacleSize == null)
            throw new InvalidOperationException("Native obstacle diagnostic fields missing");
        harmony.Patch(AccessTools.Method(typeof(Pathfinding.Pathfinder), "RegisterObstacle"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeObstacleRegistration"));
        harmony.Patch(AccessTools.Method(typeof(OccupiedCells), "FlagCells"),
            finalizer: new HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeObstacleFailure"));
        File.WriteAllText(Path.Combine(output, "obstacle-failures.tsv"),
            "wallClock\tframe\towner\trepeat\tregistered\tcurrent\texception\n");
    }

    private static string ObstacleTraceCell(string text)
    {
        return (text ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    }

    private static string ObstacleSnapshot(OccupiedCells cells, RoomHandler room)
    {
        SpeculativeRigidbody body = ObstacleBody.GetValue(cells) as SpeculativeRigidbody;
        PixelCollider collider = ObstacleCollider.GetValue(cells) as PixelCollider;
        bool custom = (bool)ObstacleCustom.GetValue(cells);
        DungeonData data = GameManager.HasInstance && GameManager.Instance.Dungeon != null
            ? GameManager.Instance.Dungeon.data : null;
        string result = "room=" + (room == null ? "null" : room.GetRoomName() + "@" + room.area.basePosition)
            + " map=" + (data == null ? "null" : data.Width + "x" + data.Height)
            + " custom=" + custom;
        if (custom) result += " base=" + ObstacleBase.GetValue(cells) + " size=" + ObstacleSize.GetValue(cells);
        else result += " bounds=" + (collider == null ? "null" : collider.UnitBottomLeft + ".." + collider.UnitTopRight);
        if (body != null)
        {
            result += " body=" + body.name + "#" + body.GetInstanceID() + " pos=" + body.transform.position
                + " root=" + body.transform.root.name + " active=" + body.gameObject.activeInHierarchy;
            foreach (Component component in body.GetComponents<Component>())
                if (component != null) result += " component=" + component.GetType().Name;
        }
        else result += " body=null-or-destroyed";
        return result;
    }

    private void ObstacleTraceError(Exception error)
    {
        if (obstacleTraceFailed) return;
        obstacleTraceFailed = true;
        try { File.WriteAllText(Path.Combine(output, "obstacle-trace-error.txt"), error.ToString()); }
        catch { }
    }

    public static void ObserveProbeObstacleRegistration(OccupiedCells cells, RoomHandler parentRoom)
    {
        RealPlayProbe p = instance;
        if (p == null || cells == null || p.obstacleOrigins.ContainsKey(cells)) return;
        try
        {
            // Bounded diagnostic history, retained across floors to identify stale registrations.
            if (p.obstacleOrigins.Count < 4096)
                p.obstacleOrigins[cells] = "frame=" + Time.frameCount + " " + ObstacleSnapshot(cells, parentRoom);
        }
        catch (Exception error) { p.ObstacleTraceError(error); }
    }

    public static Exception ObserveProbeObstacleFailure(OccupiedCells __instance, Exception __exception)
    {
        RealPlayProbe p = instance;
        if (__exception == null || p == null || __instance == null) return __exception;
        try
        {
            int count;
            if (!p.obstacleFailures.TryGetValue(__instance, out count) && p.obstacleFailures.Count >= 64)
                return __exception;
            p.obstacleFailures[__instance] = ++count;
            // Preserve repetition counts without writing another full record every failing frame.
            if ((count & (count - 1)) != 0) return __exception;
            string origin;
            if (!p.obstacleOrigins.TryGetValue(__instance, out origin)) origin = "unobserved";
            RoomHandler room = ObstacleRoom.GetValue(__instance) as RoomHandler;
            string row = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture) + "\t" + Time.frameCount
                + "\t" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(__instance) + "\t" + count
                + "\t" + ObstacleTraceCell(origin) + "\t" + ObstacleTraceCell(ObstacleSnapshot(__instance, room))
                + "\t" + ObstacleTraceCell(__exception.ToString()) + "\n";
            File.AppendAllText(Path.Combine(p.output, "obstacle-failures.tsv"), row);
        }
        catch (Exception error) { p.ObstacleTraceError(error); }
        return __exception;
    }
}
