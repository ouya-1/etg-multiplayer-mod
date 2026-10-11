using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class PressureDoorNativeIlTests
{
    private static int checks, failures;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static MethodDefinition Method(TypeDefinition type, string name)
    {
        return type.Methods.Single(m => m.Name == name);
    }
    private static bool Call(Instruction instruction, string name)
    {
        MethodReference method = instruction.Operand as MethodReference;
        return (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt)
            && method != null && method.Name == name;
    }
    private static int At(MethodDefinition method, string name)
    {
        return method.Body.Instructions.ToList().FindIndex(i => Call(i, name));
    }
    private static bool Literal(MethodDefinition method, string value)
    {
        return method.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == value);
    }
    private static bool ClearsSealed(MethodDefinition method)
    {
        return method.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld
            && ((FieldReference)i.Operand).Name == "isSealed"
            && i.Previous != null && i.Previous.OpCode == OpCodes.Ldc_I4_0);
    }
    private static bool SetsSealed(MethodDefinition method)
    {
        return method.ReturnType.FullName == "System.Void" && method.Body.Instructions.Any(i =>
            i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).Name == "isSealed"
            && i.Previous != null && i.Previous.OpCode == OpCodes.Ldc_I4_1);
    }
    private static bool Patches(MethodDefinition method, string nativeType, string target, string postfix)
    {
        bool typeFound = false, targetFound = false, postfixFound = false;
        foreach (Instruction instruction in method.Body.Instructions)
        {
            TypeReference type = instruction.Operand as TypeReference;
            if (instruction.OpCode == OpCodes.Ldtoken && type != null && type.Name == nativeType)
                typeFound = true;
            if (instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == target) targetFound = true;
            if (instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == postfix) postfixFound = true;
            if (Call(instruction, "Patch"))
            {
                if (typeFound && targetFound && postfixFound) return true;
                typeFound = targetFound = postfixFound = false;
            }
        }
        return false;
    }
    private static bool ReadsField(MethodDefinition method, string name)
    {
        return method.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldfld
            && ((FieldReference)i.Operand).Name == name);
    }
    private static bool ReadsBothPixelMasks(MethodDefinition method)
    {
        return method.Body.Instructions.Count(i => Call(i, "get_Item")) == 2
            && ReadsField(method, "m_bestPixels");
    }
    private static void MutantRejected(Instruction instruction, Func<bool> predicate, string name)
    {
        OpCode saved = instruction.OpCode;
        try { instruction.OpCode = OpCodes.Nop; Check(!predicate(), name); }
        finally { instruction.OpCode = saved; }
    }
    public static int Main(string[] args)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
        using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
        {
            TypeDefinition door = native.MainModule.GetType("DungeonDoorController");
            TypeDefinition blocker = native.MainModule.GetType("DungeonDoorSubsidiaryBlocker");
            TypeDefinition plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition assign = Method(door, "AssignPressurePlate");
            MethodDefinition trigger = Method(door, "OnPressurePlateTriggered");
            MethodDefinition unseal = Method(door, "UnsealInternal");
            MethodDefinition doUnseal = Method(door, "DoUnseal");
            TypeDefinition pressurePlate = native.MainModule.GetType("PressurePlate");
            MethodDefinition enter = Method(pressurePlate, "HandleEnterTriggerCollision");
            MethodDefinition queued = Method(pressurePlate, "Update");
            TypeDefinition pixelCollider = native.MainModule.GetType("PixelCollider");
            MethodDefinition overlap = pixelCollider.Methods.Single(m => m.Name == "Overlaps"
                && m.Parameters.Count == 2);
            TypeDefinition collisionData = native.MainModule.GetType("CollisionData");
            MethodDefinition inverse = Method(collisionData, "GetInverse");
            MethodDefinition single = Method(native.MainModule.GetType("PhysicsEngine"), "SingleCollision");
            Check(single.IsStatic && single.IsPrivate && single.ReturnType.Name == "CollisionData"
                && single.Parameters.Count == 6
                && single.Parameters[0].ParameterType.Name == "SpeculativeRigidbody"
                && single.Parameters[1].ParameterType.Name == "PixelCollider"
                && single.Parameters[3].ParameterType.Name == "PixelCollider",
                "native collision origin hook matches positional Harmony arguments");
            Check(enter.IsPrivate && enter.Parameters.Count == 3
                && enter.Parameters[0].ParameterType.Name == "SpeculativeRigidbody"
                && enter.Parameters[1].ParameterType.Name == "SpeculativeRigidbody"
                && enter.Parameters[2].ParameterType.Name == "CollisionData",
                "native contact hook signature matches positional Harmony arguments");
            Check(ReadsField(inverse, "OtherRigidbody") && ReadsField(inverse, "MyRigidbody")
                && ReadsField(inverse, "OtherPixelCollider") && ReadsField(inverse, "MyPixelCollider")
                && inverse.Body.Instructions.Count(i => i.OpCode == OpCodes.Neg) == 2
                && inverse.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld
                    && ((FieldReference)i.Operand).Name == "IsInverse"),
                "native inverse carries swapped pixel pair and negated movement");
            Check(ReadsField(enter, "PlayersCanTrigger") && ReadsField(enter, "EnemiesCanTrigger")
                && ReadsField(enter, "ArbitraryObjectsCanTrigger"),
                "native plate admission distinguishes player enemy and arbitrary object");
            Check(ReadsField(enter, "m_currentDepressors") && At(enter, "get_Count") >= 0
                && At(enter, "Add") >= 0 && At(enter, "Invoke") > At(enter, "Add"),
                "native plate tracks actual depressors before event invocation");
            Check(At(enter, "get_IsDodgeRolling") >= 0 && At(enter, "get_IsGrounded") >= 0
                && At(enter, "get_IsFlying") >= 0 && At(enter, "get_IsFoyer") >= 0
                && ReadsField(enter, "m_queuedDepressors"),
                "native foyer airborne roll has deferred contact path");
            Check(At(queued, "HandleEnterTriggerCollision") >= 0 && At(queued, "get_IsGrounded") >= 0,
                "native queued contact reenters admission after landing");
            Check(ReadsBothPixelMasks(overlap),
                "native overlap reads both pixel masks rather than only bounds");
            Instruction pixelRead = overlap.Body.Instructions.First(i => Call(i, "get_Item"));
            MutantRejected(pixelRead, () => ReadsBothPixelMasks(overlap),
                "missing native pixel mask read rejected");
            Check(assign.IsPublic && assign.Parameters.Count == 1
                && assign.Parameters[0].ParameterType.Name == "PressurePlate", "native assignment signature");
            Check(trigger.IsPrivate && trigger.Parameters.Count == 1
                && trigger.Parameters[0].ParameterType.Name == "PressurePlate", "native replay signature");
            Check(At(assign, "Combine") >= 0 && Literal(assign, "OnPressurePlateTriggered") == false
                && assign.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldftn
                    && ((MethodReference)i.Operand).Name == "OnPressurePlateTriggered"),
                "native assignment subscribes exact door handler");
            Check(At(trigger, "Remove") >= 0 && At(trigger, "DoUnseal") > At(trigger, "Remove"),
                "native trigger unsubscribes before unsealing");
            Check(trigger.Body.Instructions.Count(i => Call(i, "DoUnseal")) == 1
                && At(trigger, "Invoke") < 0, "native door handler does not broadcast plate delegate");
            Check(doUnseal.Body.Instructions.Count(i => Call(i, "UnsealInternal")) == 2
                && doUnseal.Body.Instructions.Count(i => Call(i, "Unseal")) == 1,
                "native unseal retains main door subsidiary door and blocker");
            Check(ClearsSealed(unseal), "native main door clears sealed synchronously in method body");
            Check(ClearsSealed(Method(blocker, "Unseal")), "native blocker clears sealed synchronously");
            MethodDefinition seal = Method(door, "SealInternal");
            MethodDefinition silentSeal = Method(door, "SetSealedSilently");
            MethodDefinition blockerSeal = Method(blocker, "Seal");
            Check(seal.IsPrivate && SetsSealed(seal), "native private seal sets sealed synchronously");
            Check(blockerSeal.IsPublic && SetsSealed(blockerSeal), "native blocker seal sets sealed synchronously");
            Check(silentSeal.IsPublic && silentSeal.Parameters.Count == 1
                && silentSeal.Parameters[0].ParameterType.FullName == "System.Boolean"
                && silentSeal.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld
                    && ((FieldReference)i.Operand).Name == "isSealed"
                    && i.Previous != null && i.Previous.OpCode == OpCodes.Ldarg_1),
                "native silent seal writes supplied boolean synchronously");

            MethodDefinition install = Method(plugin, "InstallDoorLockHooks");
            Check(At(install, "InstallPressureDoorBindingHooks") >= 0, "product installs binding hooks");
            Check(At(install, "InstallPressureDoorStateHooks") >= 0, "product installs state hooks");
            MethodDefinition stateHooks = Method(plugin, "InstallPressureDoorStateHooks");
            Check(At(stateHooks, "InstallPressureDoorContactHooks") >= 0,
                "product state hook installation includes contact capture");
            MethodDefinition contactHooks = Method(plugin, "InstallPressureDoorContactHooks");
            Check(At(contactHooks, "InstallPressureCollisionOriginHooks") >= 0,
                "product contact installation includes caller origin hooks");
            MethodDefinition originHooks = Method(plugin, "InstallPressureCollisionOriginHooks");
            Check(Patches(originHooks, "PhysicsEngine", "SingleCollision", "PressureOriginSinglePrefix")
                && Patches(originHooks, "PhysicsEngine", "SingleCollision", "PressureOriginSinglePostfix"),
                "product captures native caller before callbacks and checks returned collision");
            Check(At(Method(plugin, "SamplePressureContact"), "ResolvePressureCollisionOrigin") >= 0
                && At(Method(plugin, "ClearPressureDoorContacts"), "ClearPressureCollisionOrigins") >= 0,
                "product contact capture consumes origin and world reset invalidates it");
            Check(Patches(contactHooks, "PressurePlate", "HandleEnterTriggerCollision", "PressureContactPrefix")
                && Patches(contactHooks, "PressurePlate", "HandleEnterTriggerCollision", "PressureContactFinalizer"),
                "product pairs native enter with contact prefix and finalizer");
            Check(Patches(stateHooks, "DungeonDoorController", "OnPressurePlateTriggered", "PressureDoorContactPrefix"),
                "product pairs native door callback with contact commit");
            Check(At(Method(plugin, "PressureContactPrefix"), "SamplePressureContact") >= 0
                && At(Method(plugin, "PressureDoorContactPrefix"), "RememberPressureDoorContact") >= 0
                && At(Method(plugin, "SamplePressureContact"), "CopyPressurePixels") >= 0,
                "product native contact hooks reach sampler and immutable pixel copy");
            Check(At(Method(plugin, "ClearPressureDoorTerminals"), "ClearPressureDoorContacts") >= 0,
                "product world ledger cleanup invalidates contact evidence");
            Check(Literal(stateHooks, "OnPressurePlateTriggered")
                && Literal(stateHooks, "PressureDoorTriggeredPostfix") && At(stateHooks, "Patch") >= 0,
                "product patches exact native callback");
            Check(Patches(stateHooks, "DungeonDoorController", "SealInternal", "PressureDoorSealedPostfix"),
                "product pairs private seal with door observation");
            Check(Patches(stateHooks, "DungeonDoorController", "SetSealedSilently", "PressureDoorSealedPostfix"),
                "product pairs silent seal with door observation");
            Check(Patches(stateHooks, "DungeonDoorSubsidiaryBlocker", "Seal", "PressureDoorBlockerSealedPostfix"),
                "product pairs blocker seal with blocker observation");
            Check(At(Method(plugin, "PressureDoorSealedPostfix"), "ObservePressureDoorSeal") >= 0
                && At(Method(plugin, "PressureDoorBlockerSealedPostfix"), "ObservePressureDoorSeal") >= 0
                && At(Method(plugin, "ObservePressureDoorSeal"), "PublishPressureDoorTerminal") >= 0,
                "product seal callbacks reach terminal publication");
            MethodDefinition receive = Method(plugin, "HandleEnvironmentState");
            Check(At(receive, "HandlePressureDoorState") >= 0, "product environment dispatcher routes pressure state");
            Check(At(Method(plugin, "HandlePressureDoorState"), "TryRead") >= 0,
                "pressure receiver calls wire decoder");
            Check(At(Method(plugin, "TickEnvironment"), "TickPressureDoorTerminals") >= 0,
                "product environment tick drains pressure state");
            Check(At(Method(plugin, "ClearEnvironmentState"), "ClearPressureDoorTerminals") >= 0,
                "product world clear erases pressure ledger");
            MethodDefinition replay = Method(plugin, "TickPressureDoorTerminals");
            Check(Literal(replay, "OnPressurePlateTriggered") && At(replay, "Invoke") >= 0
                && At(replay, "TryFindPressureDoorBinding") >= 0, "product replay resolves binding and native callback");
            string[] surface = { "PressureDoorTriggeredPostfix", "PublishPressureDoorTerminal", "HandlePressureDoorState",
                "TickPressureDoorTerminals", "PressureDoorNativeOpen", "ObservePressureDoorSeal",
                "PressureDoorSealedPostfix", "PressureDoorBlockerSealedPostfix" };
            Check(surface.SelectMany(n => Method(plugin, n).Body.Instructions).All(i =>
                i.OpCode != OpCodes.Stfld || ((FieldReference)i.Operand).DeclaringType.Scope.Name
                    == product.MainModule.Name),
                "pressure state methods do not directly write native fields");

            Instruction clear = unseal.Body.Instructions.First(i => i.OpCode == OpCodes.Stfld
                && ((FieldReference)i.Operand).Name == "isSealed" && i.Previous.OpCode == OpCodes.Ldc_I4_0);
            MutantRejected(clear, () => ClearsSealed(unseal), "missing native synchronous clear rejected");
            Instruction set = seal.Body.Instructions.First(i => i.OpCode == OpCodes.Stfld
                && ((FieldReference)i.Operand).Name == "isSealed" && i.Previous.OpCode == OpCodes.Ldc_I4_1);
            MutantRejected(set, () => SetsSealed(seal), "missing native synchronous seal rejected");
            Instruction sealTarget = stateHooks.Body.Instructions.First(i =>
                i.OpCode == OpCodes.Ldstr && (string)i.Operand == "SealInternal");
            MutantRejected(sealTarget, () => Patches(stateHooks, "DungeonDoorController",
                "SealInternal", "PressureDoorSealedPostfix"), "missing seal observation patch rejected");
            Instruction hook = install.Body.Instructions.First(i => Call(i, "InstallPressureDoorStateHooks"));
            MutantRejected(hook, () => At(install, "InstallPressureDoorStateHooks") >= 0,
                "missing product hook installation rejected");
            MethodDefinition reset = Method(plugin, "ClearEnvironmentState");
            Instruction resetCall = reset.Body.Instructions.First(i => Call(i, "ClearPressureDoorTerminals"));
            MutantRejected(resetCall, () => At(reset, "ClearPressureDoorTerminals") >= 0,
                "missing product world cleanup rejected");
            MethodDefinition contactInstall = Method(plugin, "InstallPressureDoorStateHooks");
            Instruction contactHook = contactInstall.Body.Instructions.First(i => Call(i, "InstallPressureDoorContactHooks"));
            MutantRejected(contactHook, () => At(contactInstall, "InstallPressureDoorContactHooks") >= 0,
                "missing contact installation rejected");
            Instruction finalizerHook = contactHooks.Body.Instructions.First(i =>
                i.OpCode == OpCodes.Ldstr && (string)i.Operand == "PressureContactFinalizer");
            MutantRejected(finalizerHook, () => Patches(contactHooks, "PressurePlate",
                "HandleEnterTriggerCollision", "PressureContactFinalizer"),
                "missing contact finalizer patch rejected");
            MethodDefinition clearContacts = Method(plugin, "ClearPressureDoorTerminals");
            Instruction contactClear = clearContacts.Body.Instructions.First(i => Call(i, "ClearPressureDoorContacts"));
            MutantRejected(contactClear, () => At(clearContacts, "ClearPressureDoorContacts") >= 0,
                "missing contact world cleanup rejected");
            using (StreamWriter dump = new StreamWriter(Path.Combine(args[2], "native-pressure-il.txt")))
            {
                dump.WriteLine("nativeMvid=" + native.MainModule.Mvid + " productMvid=" + product.MainModule.Mvid);
                foreach (MethodDefinition method in new[] { enter, queued, overlap, inverse, contactHooks,
                    Method(plugin, "PressureContactPrefix"), Method(plugin, "PressureContactFinalizer"),
                    Method(plugin, "SamplePressureContact"), Method(plugin, "RememberPressureDoorContact"), clearContacts,
                    assign, trigger, doUnseal, unseal, Method(blocker, "Unseal"), seal, silentSeal, blockerSeal,
                    install, stateHooks, receive, replay, reset, Method(plugin, "ObservePressureDoorSeal") })
                {
                    dump.WriteLine(method.FullName);
                    foreach (Instruction instruction in method.Body.Instructions) dump.WriteLine(instruction);
                }
            }
        }
        Console.WriteLine("PRESSURE-NATIVE-IL checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false assembliesReadOnly=true");
        return failures == 0 ? 0 : 1;
    }
}
