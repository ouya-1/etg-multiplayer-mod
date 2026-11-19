using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class CrestStateNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { checks++; if (!value) throw new Exception("FAIL: " + label); }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static bool Call(Instruction i, string name)
    {
        return (i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt)
            && i.Operand is MethodReference && ((MethodReference)i.Operand).Name == name;
    }
    private static bool Field(Instruction i, Code code, string name)
    { return i.OpCode.Code == code && i.Operand is FieldReference && ((FieldReference)i.Operand).Name == name; }
    private static bool NativeOpenContract(MethodDefinition method)
    {
        var code = method.Body.Instructions.ToArray();
        int opened = Array.FindIndex(code, i => Field(i, Code.Stfld, "m_isOpen"));
        int consume = Array.FindIndex(code, i => Call(i, "RemovePassiveItem"));
        int motion = Array.FindIndex(code, i => Field(i, Code.Stfld, "Velocity"));
        return opened >= 0 && consume > opened && motion > consume
            && code.Any(i => i.OpCode.Code == Code.Ldc_R4 && (float)i.Operand == 4f)
            && code.Any(i => Call(i, "get_zero"))
            && code.Any(i => Call(i, "StopContinuousScreenShake"));
    }
    private static bool ObservesNativeOnce(MethodDefinition method)
    {
        return method.Body.Instructions.Count(i => Call(i, "MoveNext")) == 1
            && method.Body.Instructions.Any(i => Call(i, "CrestDoorNativeFinished"))
            && method.Body.Instructions.Any(i => i.OpCode.Code == Code.Rethrow);
    }
    private static bool ScopedInventoryStep(MethodDefinition method)
    {
        return method.Body.Instructions.Count(i => Field(i, Code.Stsfld, "crestDoorOfferingScope")) == 2
            && method.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally);
    }
    private static void Dump(StreamWriter writer, MethodDefinition method)
    { writer.WriteLine(method.FullName); foreach (var i in method.Body.Instructions) writer.WriteLine(i); }

    public static int Main(string[] args)
    {
        try
        {
            using (var native = AssemblyDefinition.ReadAssembly(args[0]))
            using (var product = AssemblyDefinition.ReadAssembly(args[1]))
            using (var dump = new StreamWriter(args[2]))
            {
                var crest = native.MainModule.Types.Single(t => t.Name == "CrestDoorController");
                var plugin = product.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
                var start = Method(crest.NestedTypes.Single(t => t.Name.Contains("<Start>")), "MoveNext");
                var open = Method(crest.NestedTypes.Single(t => t.Name.Contains("<Open>")), "MoveNext");
                var observer = plugin.NestedTypes.Single(t => t.Name == "CrestDoorOpenObserver");
                var step = Method(observer, "MoveNext");
                var tick = Method(plugin, "TickCrestDoorStates");
                var finished = Method(plugin, "CrestDoorNativeFinished");
                var initialization = Method(plugin.NestedTypes.Single(t => t.Name.Contains("<ObserveCrestDoorStart>")), "MoveNext");
                var player = native.MainModule.Types.Single(t => t.Name == "PlayerController");
                var remove = Method(player, "RemovePassiveItem");
                var guard = Method(plugin, "CrestDoorRemovePassivePrefix");
                foreach (var method in new[] { start, open, step, tick, finished, initialization, remove, guard }) Dump(dump, method);
                Check(Method(crest, "Start").ReturnType.FullName == "System.Collections.IEnumerator"
                    && Method(crest, "Open").IsPrivate && Method(crest, "Open").ReturnType.FullName == "System.Collections.IEnumerator",
                    "native lifecycle signatures match hooks");
                Check(crest.Fields.Any(f => f.Name == "m_isOpen" && f.IsPrivate && f.FieldType.FullName == "System.Boolean"),
                    "native open flag is private boolean");
                Check(start.Body.Instructions.Any(i => Field(i, Code.Ldsfld, "IsGenerating"))
                    && start.Body.Instructions.Any(i => Field(i, Code.Stfld, "OnTriggerCollision")),
                    "native initialization waits generation and wires the transition");
                Check(NativeOpenContract(open), "native open flag and crest removal precede timed movement");
                var initCode = initialization.Body.Instructions.ToArray();
                Check(Array.FindIndex(initCode, i => Call(i, "MoveNext")) >= 0
                    && Array.FindIndex(initCode, i => Call(i, "RegisterCrestDoor"))
                        > Array.FindIndex(initCode, i => Call(i, "MoveNext")),
                    "binding observer steps native initialization before registration");
                Check(ObservesNativeOnce(step), "open observer steps once checks native completion and rethrows");
                Check(new[] { "epoch", "floor", "resetSerial" }.All(name =>
                    step.Body.Instructions.Any(i => Field(i, Code.Ldfld, name))),
                    "open observer reads captured epoch floor and reset serial");
                Check(finished.Body.Instructions.Any(i => Call(i, "GetValue"))
                    && finished.Body.Instructions.Any(i => Field(i, Code.Ldfld, "Velocity"))
                    && finished.Body.Instructions.Any(i => Call(i, "get_enabled")),
                    "completion checks native open movement and crest rendering");
                Check(tick.Body.Instructions.Any(i => Call(i, "Invoke"))
                    && tick.Body.Instructions.Any(i => Call(i, "StartCoroutine"))
                    && tick.Body.Instructions.Any(i => Call(i, "BroadcastWorldPacket")),
                    "tick retains native replay and authority publication");
                Check(!tick.Body.Instructions.Concat(step.Body.Instructions).Any(i =>
                    Call(i, "SetValue") || Call(i, "set_position") || Call(i, "set_enabled")
                    || Call(i, "RemovePassiveItem") || Call(i, "LoadCustomLevel")
                    || Field(i, Code.Stfld, "Velocity") || Field(i, Code.Stfld, "m_isOpen")),
                    "replication does not directly mutate native doors inventory or loading");
                Check(Method(plugin, "InstallEnvironmentHooks").Body.Instructions.Any(i => Call(i, "InstallCrestStateHooks")),
                    "environment installs crest lifecycle hooks");
                Check(Method(plugin, "HandleEnvironmentState").Body.Instructions.Any(i => Call(i, "HandleCrestDoorState"))
                    && Method(plugin, "TickEnvironment").Body.Instructions.Any(i => Call(i, "TickCrestDoorStates"))
                    && Method(plugin, "ClearEnvironmentState").Body.Instructions.Any(i => Call(i, "ClearCrestDoorStates")),
                    "environment dispatch tick and reset are connected");
                Check(Method(plugin, "ClearCrestDoorStates").Body.Instructions.Any(i => Field(i, Code.Stfld, "crestDoorResetSerial")),
                    "network reset invalidates captured observations");
                Check(Method(plugin, "InstallCrestStateHooks").Body.Instructions.Count(i => Call(i, "Patch")) == 3
                    && Method(plugin, "InstallCrestStateHooks").Body.Instructions.Any(i =>
                        i.OpCode.Code == Code.Ldstr && (string)i.Operand == "CrestDoorRemovePassivePrefix"),
                    "native lifecycle and scoped inventory hooks are installed");
                Check(remove.ReturnType.FullName == "System.Void" && remove.Parameters.Count == 1
                    && remove.Parameters[0].ParameterType.FullName == "System.Int32"
                    && remove.Body.Instructions.Any(i => Call(i, "FindIndex"))
                    && remove.Body.Instructions.Any(i => Call(i, "RemovePassiveItemAt")),
                    "native removal uses first matching index before native removal");
                Check(guard.Body.Instructions.Any(i => Call(i, "Find"))
                    && guard.Body.Instructions.Count(i => Call(i, "ReferenceEquals")) == 2
                    && guard.Body.Instructions.Any(i => Field(i, Code.Stfld, "consumed")),
                    "guard checks native target identity player and one-shot receipt");
                Check(ScopedInventoryStep(step), "inventory scope is installed and restored with finally");
                Check(Method(plugin, "HandleCrestDoorState").Body.Instructions.Count(i => Call(i, "CaptureCrestDoorOffering")) == 1
                    && tick.Body.Instructions.All(i => !Call(i, "CaptureCrestDoorOffering")),
                    "inventory capture belongs to admission not delayed replay tick");
                var request = Method(plugin, "ApplyCrestDoorRequest");
                var holder = Method(plugin, "ReportedCrestHolder");
                var failed = Method(plugin, "CrestDoorRequestFailed");
                var ack = Method(plugin, "HandleEnvironmentAck");
                var expiry = Method(plugin, "TickEnvironmentRequests");
                foreach (var method in new[] { request, holder, failed, ack, expiry }) Dump(dump, method);
                Check(request.Body.Instructions.Any(i => Call(i, "ReportedCrestHolder"))
                    && request.Body.Instructions.Any(i => Call(i, "StartCoroutine"))
                    && request.Body.Instructions.All(i => !Call(i, "CaptureCrestDoorOffering")),
                    "host validates the reported holder before native open");
                Check(holder.Body.Instructions.Any(i => Call(i, "TryGetValue"))
                    && holder.Body.Instructions.Any(i => Call(i, "Split"))
                    && holder.Body.Instructions.Any(i => Call(i, "TryParse")),
                    "host reads the remote equipment ids reported with vitals");
                Check(failed.Body.Instructions.Any(i => Field(i, Code.Ldfld, "requestPending"))
                    && failed.Body.Instructions.Any(i => Field(i, Code.Ldfld, "requestTxn")),
                    "failed request clears the matching door claim");
                Check(ack.Body.Instructions.Any(i => Call(i, "CrestDoorRequestFailed"))
                    && expiry.Body.Instructions.Any(i => Call(i, "CrestDoorRequestFailed")),
                    "environment ACK and timeout paths clear the crest request");
                var conversation = Method(plugin.NestedTypes.Single(t => t.Name.Contains("<RunCrestConversation>")), "MoveNext");
                var schedule = Method(plugin, "ScheduleCrestDoorOffering");
                var selection = Method(plugin, "CrestConversationOfferingCurrent");
                foreach (var method in new[] { conversation, schedule, selection }) Dump(dump, method);
                Check(conversation.Body.Instructions.Count(i => Call(i, "CrestConversationOfferingCurrent")) == 3
                    && conversation.Body.Instructions.Any(i => Call(i, "ScheduleCrestDoorOffering")),
                    "conversation checks selected instance for display response and commit");
                Check(schedule.Body.Instructions.Any(i => Call(i, "RequireOffering"))
                    && schedule.Body.Instructions.Any(i => Call(i, "StartCoroutine"))
                    && schedule.Body.Instructions.Any(i => Call(i, "Dispose")),
                    "scheduled native observer receives selection and owns failed scheduling cleanup");
                Check(selection.Body.Instructions.Any(i => Call(i, "Find"))
                    && selection.Body.Instructions.Any(i => Call(i, "ReferenceEquals")),
                    "confirmation checks first native id target by object identity");
                Check(step.Body.Instructions.Any(i => Call(i, "CrestConversationOfferingCurrent")),
                    "first native step revalidates confirmed selection");

                var consume = open.Body.Instructions.First(i => Call(i, "RemovePassiveItem"));
                consume.OpCode = OpCodes.Nop; consume.Operand = null;
                Check(!NativeOpenContract(open), "missing native consumption instruction rejected");
                var advance = step.Body.Instructions.First(i => Call(i, "MoveNext"));
                advance.OpCode = OpCodes.Nop; advance.Operand = null;
                Check(!ObservesNativeOnce(step), "missing native advance instruction rejected");
                var restores = step.Body.Instructions.Last(i => Field(i, Code.Stsfld, "crestDoorOfferingScope"));
                restores.OpCode = OpCodes.Nop; restores.Operand = null;
                Check(!ScopedInventoryStep(step), "missing inventory scope restore instruction rejected");
            }
            Console.WriteLine("PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
