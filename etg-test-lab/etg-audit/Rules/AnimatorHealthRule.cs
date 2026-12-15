using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class AnimatorHealthRule
{
    internal static void Run(AuditContext ctx)
    {
        var apply = ctx.Product("EtgMultiplayer.EtgMultiplayerPlugin", "ApplyEnemyBodyFrame");
        var start = ctx.Product("EtgMultiplayer.ReplicaRootPlayback", ".ctor");
        var restore = ctx.Product("EtgMultiplayer.ReplicaRootPlayback", "Restore");
        var playing = AuditContext.Call(apply, "get_Playing");
        var run = AuditContext.Call(apply, "Play");
        var offscreen = Write(start);
        var release = Write(restore);
        bool shape = playing != null && run != null && offscreen != null && offscreen.Previous != null
            && offscreen.Previous.OpCode.Code == Code.Ldc_I4_1 && release != null;
        ctx.Result.Add("animator", shape ? "VERIFIED" : "UNKNOWN", apply, playing,
            shape ? "Playing/Play plus offscreen enable/restore observed; no rendered frame guarantee"
                : "Root playback restart/offscreen shape incomplete");
    }
    private static Instruction Write(MethodDefinition m)
    {
        return m == null || !m.HasBody ? null : m.Body.Instructions.FirstOrDefault(i => i.OpCode.Code == Code.Stfld
            && i.Operand is FieldReference && ((FieldReference)i.Operand).Name == "alwaysUpdateOffscreen"
            && ((FieldReference)i.Operand).DeclaringType.Name == "tk2dSpriteAnimator");
    }
}
