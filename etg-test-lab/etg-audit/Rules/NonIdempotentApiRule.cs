using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class NonIdempotentApiRule
{
    internal static void Run(AuditContext ctx)
    {
        const string rule = "deregister";
        var native = ctx.Native("Dungeonator.RoomHandler", "DeregisterInteractable");
        var replay = ctx.Product("EtgMultiplayer.EtgMultiplayerPlugin", "ReplayKickable");
        var helper = ctx.Product("EtgMultiplayer.EtgMultiplayerPlugin", "DeregisterRollingKickable");
        if (native == null || AuditContext.Call(native, "LogError") == null || replay == null)
        {
            ctx.Result.Add(rule, "UNKNOWN", replay, null, "Native removal or replay sink unavailable"); return;
        }
        var direct = AuditContext.Call(replay, "ForceDeregister");
        if (direct != null && AuditContext.Call(replay, "IsRegistered") == null && helper == null)
        {
            ctx.Result.Add(rule, "FAIL", replay, direct, "Replay directly calls native ForceDeregister without membership check"); return;
        }
        var check = AuditContext.Call(helper, "IsRegistered");
        var sink = AuditContext.Call(helper, "DeregisterInteractable");
        var branch = check == null ? null : check.Next;
        var end = branch == null ? null : branch.Operand as Instruction;
        bool matched = false;
        if (end != null && sink != null && (branch.OpCode.Code == Code.Brfalse || branch.OpCode.Code == Code.Brfalse_S)
            && branch.Offset < sink.Offset && end.Offset > sink.Offset && check.Previous != null && sink.Previous != null)
        {
            var a = check.Previous.Operand as FieldReference;
            var b = sink.Previous.Operand as FieldReference;
            bool skip = helper.Body.Instructions.Any(i => i != branch && i.Operand is Instruction &&
                ((Instruction)i.Operand).Offset > branch.Offset && ((Instruction)i.Operand).Offset <= sink.Offset);
            matched = a != null && b != null && a.FullName == b.FullName && !skip
                && check.Previous.Previous != null && sink.Previous.Previous != null
                && check.Previous.Previous.Previous != null && sink.Previous.Previous.Previous != null
                && SameLoad(check.Previous.Previous.Previous, sink.Previous.Previous.Previous);
        }
        bool guarded = matched && AuditContext.Call(replay, "DeregisterRollingKickable") != null;
        ctx.Result.Add(rule, guarded ? "VERIFIED" : "UNKNOWN", guarded ? helper : replay, guarded ? sink : direct,
            guarded ? "Same-room/argument membership guard bypasses removal on false" : "Could not prove same-object membership dominance");
    }
    private static bool SameLoad(Instruction a, Instruction b)
    {
        return a.OpCode == b.OpCode && (a.OpCode.Code == Code.Ldloc_0 || a.OpCode.Code == Code.Ldloc_1
            || a.OpCode.Code == Code.Ldloc_2 || a.OpCode.Code == Code.Ldloc_3
            || (a.OpCode.Code == Code.Ldloc || a.OpCode.Code == Code.Ldloc_S) && object.Equals(a.Operand, b.Operand));
    }
}
