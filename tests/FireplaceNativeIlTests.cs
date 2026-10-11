using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class FireplaceNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception("FAIL: " + name);
    }
    private static MethodDefinition Method(TypeDefinition type, string name)
    {
        return type.Methods.Single(m => m.Name == name);
    }
    private static bool Calls(Instruction i, string type, string name)
    {
        var m = i.Operand as MethodReference;
        return (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
            && m != null && m.DeclaringType.Name == type && m.Name == name;
    }
    private static int At(MethodDefinition m, string type, string name)
    {
        return m.Body.Instructions.ToList().FindIndex(i => Calls(i, type, name));
    }
    private static bool Field(MethodDefinition m, OpCode code, string name)
    {
        return m.Body.Instructions.Any(i => i.OpCode == code
            && i.Operand is FieldReference && ((FieldReference)i.Operand).Name == name);
    }
    private static MethodDefinition MoveNext(MethodDefinition factory)
    {
        var ctor = factory.Body.Instructions.Where(i => i.OpCode == OpCodes.Newobj)
            .Select(i => (MethodReference)i.Operand).Single();
        return Method(ctor.DeclaringType.Resolve(), "MoveNext");
    }
    private static bool Patch(MethodDefinition install, string target, string hook)
    {
        bool native = false, foundTarget = false, foundHook = false;
        foreach (var i in install.Body.Instructions)
        {
            if (i.OpCode == OpCodes.Ldtoken && i.Operand is TypeReference
                && ((TypeReference)i.Operand).Name == "FireplaceController") native = true;
            if (i.OpCode == OpCodes.Ldstr && (string)i.Operand == target) foundTarget = true;
            if (i.OpCode == OpCodes.Ldstr && (string)i.Operand == hook) foundHook = true;
            if (Calls(i, "Harmony", "Patch"))
            {
                if (native && foundTarget && foundHook) return true;
                native = foundTarget = foundHook = false;
            }
        }
        return false;
    }
    private static void RejectRemoved(Instruction i, Func<bool> predicate, string name)
    {
        var saved = i.OpCode;
        try { i.OpCode = OpCodes.Nop; Check(!predicate(), name); }
        finally { i.OpCode = saved; }
    }
    public static int Main(string[] args)
    {
        try
        {
            using (var native = AssemblyDefinition.ReadAssembly(args[0]))
            using (var product = AssemblyDefinition.ReadAssembly(args[1]))
            {
                var fire = native.MainModule.GetType("FireplaceController");
                var door = native.MainModule.GetType("SecretRoomManager");
                var plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
                var start = Method(fire, "Start");
                var interact = Method(fire, "Interact");
                var extinguish = Method(fire, "OnFireExtinguished");
                Check(start.IsPrivate && !start.IsStatic && start.Parameters.Count == 0
                    && start.ReturnType.FullName == "System.Collections.IEnumerator", "native Start iterator signature");
                Check(interact.IsPublic && interact.Parameters.Count == 1
                    && interact.Parameters[0].ParameterType.Name == "PlayerController", "native Interact signature");
                Check(!interact.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldarg_1
                    || ((i.OpCode == OpCodes.Ldarg || i.OpCode == OpCodes.Ldarg_S)
                        && i.Operand == interact.Parameters[0])), "native switch does not use surrogate interactor");
                Check(extinguish.IsPrivate && extinguish.Parameters.Count == 0,
                    "native extinguish signature");
                Check(fire.Fields.Single(f => f.Name == "m_flipped").FieldType.FullName == "System.Boolean"
                    && fire.Fields.Single(f => f.Name == "OnInteract").FieldType.FullName == "System.Action",
                    "native reflected fields match adapter");
                var nativeStart = MoveNext(start);
                Check(nativeStart.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldftn
                    && ((MethodReference)i.Operand).DeclaringType.Name == "SecretRoomManager"
                    && ((MethodReference)i.Operand).Name == "OpenDoor"), "Start binds native secret door callback");
                Check(Field(nativeStart, OpCodes.Ldsfld, "IsGenerating")
                    && At(nativeStart, "Pathfinder", "FlagRoomAsDirty") >= 0,
                    "Start includes generation wait and final native pathing initialization");
                Check(Field(interact, OpCodes.Ldfld, "m_flipped")
                    && Field(interact, OpCodes.Stfld, "m_flipped")
                    && At(interact, "Action", "Invoke") >= 0, "native switch retains one-shot and callback");
                Check(At(extinguish, "Delegate", "Remove") >= 0
                    && At(extinguish, "Behaviour", "set_enabled") >= 0
                    && At(extinguish, "GameObject", "SetActive") >= 0,
                    "native extinguish owns subscriptions grate and fire side effects");
                var open = Method(door, "OpenDoor");
                Check(At(open, "SecretRoomManager", "set_IsOpen") >= 0
                    && At(open, "SecretRoomManager", "HandleDoorOpening") > At(open, "SecretRoomManager", "set_IsOpen")
                    && At(open, "MonoBehaviour", "StartCoroutine") >= 0,
                    "native IsOpen precedes asynchronous door opening, not passage proof");
                var animation = MoveNext(Method(door, "HandleDoorOpening"));
                Check(At(animation, "SecretRoomManager", "OnFinishedOpeningDoors") >= 0,
                    "native door coroutine owns completion");
                Check(At(Method(plugin, "InstallEnvironmentHooks"), "EtgMultiplayerPlugin", "InstallFireplaceHooks") >= 0,
                    "product installs fireplace hooks");
                var install = Method(plugin, "InstallFireplaceHooks");
                Check(Patch(install, "Start", "FireplaceStartPostfix")
                    && Patch(install, "Interact", "FireplaceInteractPrefix"), "product patches exact native lifecycle and switch");
                Check(Field(install, OpCodes.Ldsfld, "fireplaceExtinguishMethod")
                    && install.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr
                        && (string)i.Operand == "FireplaceExtinguishPrefix"), "product patches reflected extinguish");
                var observe = MoveNext(Method(plugin, "ObserveFireplaceStart"));
                Check(At(observe, "IEnumerator", "MoveNext") >= 0
                    && At(observe, "EtgMultiplayerPlugin", "RegisterFireplaceBinding") >= 0,
                    "product iterator reaches original lifecycle then binding");
                Check(At(Method(plugin, "TickEnvironment"), "EtgMultiplayerPlugin", "TickFireplaces") >= 0
                    && At(Method(plugin, "ClearEnvironmentState"), "EtgMultiplayerPlugin", "ClearFireplaces") >= 0
                    && At(Method(plugin, "HandleEnvironmentState"), "EtgMultiplayerPlugin", "HandleFireplaceState") >= 0,
                    "product dispatcher tick and world reset integrated");
                var replay = Method(plugin, "ReplayFireplace");
                Check(At(replay, "FireplaceController", "Interact") >= 0
                    && At(replay, "MethodBase", "Invoke") >= 0, "replay uses native entry points");
                Check(!replay.Body.Instructions.Any(i => Calls(i, "SecretRoomManager", "OpenDoor")
                    || Calls(i, "Behaviour", "set_enabled") || Calls(i, "GameObject", "SetActive")),
                    "replay does not replace native door or collider transitions");
                RejectRemoved(replay.Body.Instructions.First(i => Calls(i, "FireplaceController", "Interact")),
                    () => At(replay, "FireplaceController", "Interact") >= 0, "missing native replay call rejected");
                RejectRemoved(open.Body.Instructions.First(i => Calls(i, "MonoBehaviour", "StartCoroutine")),
                    () => At(open, "MonoBehaviour", "StartCoroutine") >= 0, "missing native coroutine rejected");
                File.WriteAllLines(args[2], new[] { start, nativeStart, interact, extinguish, open, animation, install, observe, replay }
                    .SelectMany(m => new[] { m.FullName }.Concat(m.Body.Instructions.Select(i => i.ToString()))));
            }
            Console.WriteLine("PASS native IL checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }
}
