using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;

public sealed partial class RuntimeDiffProbe
{
    static string groundCase;
    static readonly StringBuilder groundOps = new StringBuilder(4096);
    static int groundSerial, groundTotal, groundApplied, groundBaseline;
    static int GroundActivity() { return groundSerial; }
    static bool groundInstalled;

    partial void InstallCheeseGoopProbe(string labScenario)
    {
        if (labScenario != "gun_goop") return;
        Install("gun_goop", delegate {
            Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
            if (role == "host")
            {
                Type journal = t.Assembly.GetType("EtgMultiplayer.GoopLiveJournalPolicy", true);
                Patch(AccessTools.Method(journal,"Append"),null,"GroundPublished");
            }
            else Patch(AccessTools.Method(t,"ApplyGoopOp"),null,"GroundReplayed");
            groundInstalled = true;
        });
    }

    static object GroundRead(object o, string field)
    {
        return Read(Member(o.GetType(), field),o);
    }

    static void GroundPublished(object __2, bool __runOriginal)
    {
        if (__runOriginal) GroundOp(__2, true, "op");
    }

    static void GroundReplayed(object __0, bool __result, bool __runOriginal)
    {
        GroundOp(__0, __runOriginal && __result, "kind");
    }

    static void GroundOp(object op, bool ok, string kind)
    {
        // Include out-of-window attempts in the driver's silence clock, never in case evidence.
        ++groundSerial;
        if (groundCase == null) return;
        try
        {
            // Keep every id, transform, coordinate and result, but only enqueue one row per 128 attempts.
            if (groundOps.Length != 0) groundOps.Append(',');
            groundOps.Append('[').Append(GroundRead(op,"opId")).Append(',').Append(GroundRead(op,kind))
                .Append(',').Append(GroundRead(op,"definitionIndex"))
                .Append(',').Append(Convert.ToString(GroundRead(op,"ax"),CultureInfo.InvariantCulture))
                .Append(',').Append(Convert.ToString(GroundRead(op,"ay"),CultureInfo.InvariantCulture))
                .Append(',').Append(Yes(ok)).Append(']');
            if (ok) ++groundApplied;
            if (++groundTotal % 128 == 0) FlushGroundOps();
        }
        catch (Exception) { groundInstalled = false; }
    }

    static void FlushGroundOps()
    {
        if (groundOps.Length == 0) return;
        active.Add("goop_ops", "{\"caseId\":" + Quote(groundCase) + ",\"items\":[" + groundOps + "]}");
        groundOps.Length = 0;
    }

    static bool GroundUnlit()
    {
        FlushGroundOps();
        bool found = false;
        foreach (var m in StaticReferenceManager.AllGoops)
        {
            if (m == null) continue;
            foreach (object cell in ((IDictionary)GroundRead(m,"m_goopedCells")).Values)
            {
                if ((bool)GroundRead(cell,"IsOnFire")) return false;
                found = true;
            }
        }
        return found;
    }

    static void GroundSample(string tag,string phase)
    {
        if (phase == "base")
        {
            groundCase = tag;
            groundTotal = groundApplied = 0;
        }
        FlushGroundOps();
        var cells = new List<string>();
        foreach (var m in StaticReferenceManager.AllGoops)
        {
            if (m == null) continue;
            IDictionary map = (IDictionary)GroundRead(m,"m_goopedCells");
            if (m.goopDefinition == null && map.Count != 0) { groundInstalled = false; continue; }
            foreach (DictionaryEntry entry in map)
            {
                IntVector2 pos = (IntVector2)entry.Key;
                string key = Quote(m.goopDefinition.name) + "," + pos.x + "," + pos.y;
                object data = entry.Value;
                cells.Add("[" + key + "," + Yes((bool)GroundRead(data,"IsOnFire"))
                    + "," + Yes((bool)GroundRead(data,"IsElectrified")) + "," + Yes((bool)GroundRead(data,"IsFrozen")) + "]");
            }
        }
        // A baseline is an observation, not a mask: never subtract pre-existing cells.
        if (phase == "base") groundBaseline = cells.Count;
        active.Add("goop_grid","{\"caseId\":" + Quote(tag) + ",\"phase\":" + Quote(phase)
            + ",\"ready\":" + Yes(groundInstalled) + ",\"baseline\":" + groundBaseline
            + ",\"ops\":" + groundTotal + ",\"applied\":" + groundApplied
            + ",\"cells\":[" + String.Join(",",cells.ToArray()) + "]}");
        if (phase == "after") groundCase = null;
    }
}
