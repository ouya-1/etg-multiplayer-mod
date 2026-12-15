using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class QuarantineEntryRule
{
    internal static void Run(AuditContext ctx, HarmonyIndex harmony)
    {
        const string rule = "quarantine";
        var placement = ctx.Native("AIActor", "ConfigureOnPlacement");
        var entry = ctx.Native("AIActor", "OnPlayerEntered");
        var utility = ctx.Native("DungeonPlaceableUtility", "InstantiateDungeonPlaceable");
        var configure = utility != null ? AuditContext.Call(utility, "ConfigureOnPlacement") : null;
        if (configure == null)
            configure = ctx.Game.ContainsKey("DungeonPlaceableUtility") ? ctx.Game["DungeonPlaceableUtility"].Methods
                .Where(m => m.Name == "InstantiateDungeonPlaceable").Select(m => AuditContext.Call(m, "ConfigureOnPlacement"))
                .FirstOrDefault(i => i != null) : null;
        var subscription = AuditContext.Call(placement, "add_Entered");
        bool bound = placement != null && placement.HasBody && entry != null &&
            placement.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldftn && i.Operand is MethodReference &&
                ((MethodReference)i.Operand).FullName == entry.FullName);
        if (configure == null || ((MethodReference)configure.Operand).DeclaringType.Name != "IPlaceConfigurable"
            || subscription == null || !bound || AuditContext.Call(entry, "Initialize") == null || AuditContext.Call(entry, "TeleportSomewhere") == null)
        {
            ctx.Result.Add(rule, "UNKNOWN", placement, subscription, "Native interface/delegate/sink chain incomplete"); return;
        }
        var guard = ctx.Product("EtgMultiplayer.EtgMultiplayerPlugin", "QuarantinedEnemyPlayerEnteredPrefix");
        var exact = harmony.Sites.FirstOrDefault(s => s.Target == entry && s.Caller.HasBody &&
            s.Caller.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldstr && (string)i.Operand == "QuarantinedEnemyPlayerEnteredPrefix"));
        bool marker = guard != null && guard.HasBody && guard.ReturnType.FullName == "System.Boolean"
            && guard.Parameters.Count == 1 && guard.Parameters[0].Name == "__instance"
            && guard.Parameters[0].ParameterType.FullName == "AIActor"
            && guard.Body.Instructions.Any(i => i.Operand is GenericInstanceMethod
                && ((GenericInstanceMethod)i.Operand).Name == "GetComponent"
                && ((GenericInstanceMethod)i.Operand).GenericArguments.Any(a => a.Name == "NativeEnemyQuarantine"))
            && AuditContext.Call(guard, "get_IsClient") != null;
        ctx.Result.Add(rule, exact != null && marker ? "VERIFIED" : "UNKNOWN", guard, AuditContext.Call(guard, "GetComponent"),
            exact != null && marker ? "Exact room-entry target and typed client/marker guard found (static shape)"
                : "Room callback reaches native sinks; exact guard could not be proved");
    }
}
