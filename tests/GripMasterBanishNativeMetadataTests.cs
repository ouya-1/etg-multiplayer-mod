using System;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class GripMasterBanishNativeMetadataTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static MethodDefinition Method(TypeDefinition type, string name)
    {
        foreach (MethodDefinition method in type.Methods) if (method.Name == name) return method;
        throw new InvalidOperationException(type.FullName + "." + name);
    }
    private static bool Calls(MethodDefinition method, string type, string name)
    {
        foreach (Instruction instruction in method.Body.Instructions)
        {
            MethodReference call = instruction.Operand as MethodReference;
            if (call != null && call.DeclaringType.FullName == type && call.Name == name) return true;
        }
        return false;
    }
    public static int Main(string[] args)
    {
        using (ModuleDefinition native = ModuleDefinition.ReadModule(args[0]))
        {
            TypeDefinition grip = native.GetType("GripMasterBehavior");
            Check(Method(grip, "AnimationEventTriggered").Parameters.Count == 3,
                "actual animation-event signature accepts capture hook parameters");
            Check(Method(grip, "ContinuousUpdate").ReturnType.FullName == "ContinuousBehaviorResult",
                "actual continuous update accepts pending result hook");
            Check(Calls(Method(grip, "AnimationEventTriggered"), "PlayerController", "get_CanBeGrabbed"),
                "native hit reads true grabbability, not health positivity");
            MethodDefinition force = Method(grip, "ForceAnimateCR");
            Check(force.ReturnType.FullName == "System.Collections.IEnumerator" && force.Parameters.Count == 1,
                "actual ForceAnimateCR can be advanced as native iterator");
            TypeDefinition forceIterator = null;
            foreach (TypeDefinition nested in grip.NestedTypes)
                if (nested.Name.Contains("ForceAnimateCR")) forceIterator = nested;
            MethodDefinition forceMove = Method(forceIterator, "MoveNext");
            bool usesPlayer = false;
            foreach (Instruction instruction in forceMove.Body.Instructions)
            {
                FieldReference field = instruction.Operand as FieldReference;
                if (instruction.OpCode == OpCodes.Ldfld && field != null
                    && field.FieldType.FullName == "PlayerController") usesPlayer = true;
            }
            Check(!usesPlayer && Calls(forceMove, "AIAnimator", "UpdateAnimation")
                && Calls(forceMove, "BehaviorSpeculator", "InterruptAndDisable")
                && Calls(forceMove, "UnityEngine.Object", "Destroy"),
                "actual retirement does not dereference player, animates then interrupts/destroys without damage");
            TypeDefinition player = native.GetType("PlayerController");
            Check(Method(player, "RespawnInPreviousRoom").Parameters.Count == 4
                && Method(player, "RespawnInPreviousRoom").Parameters[0].ParameterType.FullName == "System.Boolean",
                "actual native respawn signature includes heal/style/reset/destination");
            Check(Method(player, "ToggleRenderer").IsPublic && Method(player, "ToggleGunRenderers").IsPublic
                && Method(player, "ToggleHandRenderers").IsPublic, "cleanup renderer methods are public native APIs");
            TypeDefinition iterator = null;
            foreach (TypeDefinition nested in player.NestedTypes)
                if (nested.Name.Contains("HandleResetAndRespawn_CR")) iterator = nested;
            MethodDefinition move = Method(iterator, "MoveNext");
            int gameTypeReads = 0;
            foreach (Instruction instruction in move.Body.Instructions)
            {
                MethodReference method = instruction.Operand as MethodReference;
                if (method != null && method.DeclaringType.FullName == "GameManager"
                    && method.Name == "get_CurrentGameType") gameTypeReads++;
            }
            Check(gameTypeReads == 3, "actual respawn iterator has three narrow coop getter substitution sites (observed="
                + gameTypeReads + ")");
            Check(Calls(move, "PlayerController", "ForceChangeRoom")
                && Calls(move, "PlayerController", "Reinitialize")
                && Calls(move, "GameManager", "ForceUnpause")
                && Calls(move, "Dungeonator.RoomHandler", "ResetPredefinedRoomLikeDarkSouls")
                && Calls(move, "Projectile", "DieInAir"), "actual native tail owns room/player/unpause/reset/projectile effects");
            Check(Method(native.GetType("Projectile"), "DieInAir").Parameters.Count == 4,
                "actual projectile clear has a unique four-optional-parameter method");
            Check(Method(native.GetType("AIAnimator"), "Update").IsPublic,
                "automatic AI animation can be scoped without disabling completion callbacks");
            TypeDefinition room = native.GetType("Dungeonator.RoomHandler");
            bool dependencies = false;
            foreach (FieldDefinition field in room.Fields)
                if (field.Name == "DarkSoulsRoomResetDependencies") dependencies = field.IsPublic;
            Check(dependencies, "native reset dependency list is publicly accessible");
        }
        Console.WriteLine("GRIPMASTER_NATIVE_METADATA checks=" + checks + " failures=" + failures
            + " nativeMethodExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
