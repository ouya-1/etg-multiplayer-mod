using System;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class LoopAudioPairRule
{
    internal static void Run(AuditContext ctx)
    {
        var plays = new Dictionary<string, List<KeyValuePair<MethodDefinition, Instruction>>>(StringComparer.OrdinalIgnoreCase);
        var stops = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int byId = 0;
        foreach (var m in ctx.ModMethods)
        {
            if (!m.HasBody) continue;
            foreach (var i in m.Body.Instructions)
            {
                var call = i.Operand as MethodReference;
                if (call == null || call.DeclaringType.Name != "AkSoundEngine") continue;
                if (call.Name == "StopPlayingID") { byId++; continue; }
                if (call.Name != "PostEvent") continue;
                for (var at = i.Previous; at != null && i.Offset - at.Offset <= 40; at = at.Previous)
                {
                    if (at.OpCode.FlowControl == FlowControl.Branch || at.OpCode.FlowControl == FlowControl.Cond_Branch) break;
                    var text = at.Operand as string;
                    if (at.OpCode.Code != Code.Ldstr || text == null) continue;
                    if (text.IndexOf("_loop", StringComparison.OrdinalIgnoreCase) < 0) break;
                    if (text.StartsWith("Stop_", StringComparison.OrdinalIgnoreCase)) stops.Add(text.Substring(5));
                    else if (text.StartsWith("Play_", StringComparison.OrdinalIgnoreCase))
                    {
                        string key = text.Substring(5);
                        List<KeyValuePair<MethodDefinition, Instruction>> list;
                        if (!plays.TryGetValue(key, out list)) plays.Add(key, list = new List<KeyValuePair<MethodDefinition, Instruction>>());
                        list.Add(new KeyValuePair<MethodDefinition, Instruction>(m, i));
                    }
                    break;
                }
            }
        }
        foreach (var group in plays)
            foreach (var hit in group.Value)
                ctx.Result.Add("loopaudio", "LEAD", hit.Key, hit.Value, group.Key + ": Play sites=" + group.Value.Count
                    + ", named Stop=" + (stops.Contains(group.Key) ? "present" : "absent")
                    + ", mod StopPlayingID sites=" + byId + "; verify emitter, playing ID and teardown");
    }
}
