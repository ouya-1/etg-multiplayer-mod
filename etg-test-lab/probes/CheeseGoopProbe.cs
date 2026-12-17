using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;

public sealed partial class RuntimeDiffProbe
{
    static string groundCase;
    static readonly HashSet<string> groundBase = new HashSet<string>();
    static bool groundInstalled;

    partial void InstallCheeseGoopProbe(string labScenario)
    {
        if (labScenario != "gun_goop") return;
        Install("gun_goop", delegate {
            Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
            if (role == "host") Patch(AccessTools.Method(t,"GoopAppend"),null,"GroundPublished");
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
        if (groundCase == null) return;
        try
        {
            active.Add("goop_op","{\"caseId\":" + Quote(groundCase) + ",\"opId\":" + GroundRead(op,"opId")
                + ",\"kind\":" + GroundRead(op,kind) + ",\"index\":" + GroundRead(op,"definitionIndex")
                + ",\"x\":" + Convert.ToString(GroundRead(op,"ax"),CultureInfo.InvariantCulture)
                + ",\"y\":" + Convert.ToString(GroundRead(op,"ay"),CultureInfo.InvariantCulture)
                + ",\"applied\":" + Yes(ok) + "}");
        }
        catch (Exception) { groundInstalled = false; }
    }

    static void GroundSample(string tag,string phase)
    {
        if (phase == "base") { groundBase.Clear(); groundCase = tag; }
        var cells = new List<string>();
        foreach (var m in StaticReferenceManager.AllGoops)
        {
            if (m == null || m.goopDefinition == null) continue;
            IDictionary map = (IDictionary)GroundRead(m,"m_goopedCells");
            foreach (DictionaryEntry entry in map)
            {
                IntVector2 pos = (IntVector2)entry.Key;
                string key = Quote(m.goopDefinition.name) + "," + pos.x + "," + pos.y;
                if (phase == "base") { groundBase.Add(key); continue; }
                if (groundBase.Contains(key)) continue;
                object data = entry.Value;
                cells.Add("[" + key + "," + Yes((bool)GroundRead(data,"IsOnFire"))
                    + "," + Yes((bool)GroundRead(data,"IsElectrified")) + "," + Yes((bool)GroundRead(data,"IsFrozen")) + "]");
            }
        }
        active.Add("goop_grid","{\"caseId\":" + Quote(tag) + ",\"phase\":" + Quote(phase)
            + ",\"ready\":" + Yes(groundInstalled) + ",\"baseline\":" + groundBase.Count
            + ",\"cells\":[" + String.Join(",",cells.ToArray()) + "]}");
        if (phase == "after") groundCase = null;
    }
}
