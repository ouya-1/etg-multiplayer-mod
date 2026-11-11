using System;
using System.Collections.Generic;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class BelloReactionNativeIlTests
{
    private static int checks, failures;

    private static void Check(bool passed, string name)
    {
        checks++;
        if (passed) return;
        failures++;
        Console.WriteLine("FAIL " + name);
    }

    private static MethodDefinition Method(TypeDefinition type, string name)
    {
        foreach (MethodDefinition method in type.Methods) if (method.Name == name) return method;
        throw new InvalidOperationException("Missing native method " + type.Name + "." + name);
    }

    private static bool Calls(MethodDefinition method, string owner, string name)
    {
        foreach (Instruction instruction in method.Body.Instructions)
        {
            MethodReference called = instruction.Operand as MethodReference;
            if (called != null && called.DeclaringType.Name == owner && called.Name == name) return true;
        }
        return false;
    }

    public static int Main(string[] arguments)
    {
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(arguments[0]))
        {
            TypeDefinition shop = null, player = null, bank = null;
            foreach (TypeDefinition type in assembly.MainModule.Types)
            {
                if (type.Name == "BaseShopController") shop = type;
                if (type.Name == "PlayerController") player = type;
                if (type.Name == "AIBulletBank") bank = type;
            }
            MethodDefinition update = Method(shop, "Update");
            int presenceSeeds = 0;
            IList<Instruction> body = update.Body.Instructions;
            for (int index = 3; index < body.Count; index++)
            {
                MethodReference getter = body[index - 3].Operand as MethodReference;
                if (body[index].OpCode == OpCodes.Ldc_I4_0 && getter != null && getter.Name == "get_State"
                    && getter.DeclaringType.Name == "BaseShopController" && body[index - 2].OpCode == OpCodes.Ldc_I4_2
                    && (body[index - 1].OpCode == OpCodes.Bne_Un || body[index - 1].OpCode == OpCodes.Bne_Un_S)) presenceSeeds++;
            }
            Check(presenceSeeds == 1, "actual Hostile presence bool has exactly one transpiler anchor");
            Check(Calls(update, "PlayerController", "get_IsFiring") && Calls(update, "BaseShopController", "PlayerFired"),
                "shop consumes player firing not gun or projectile events");
            MethodDefinition firing = Method(shop, "PlayerFired");
            bool strictDelay = false, warning = false, betrayal = false;
            foreach (Instruction instruction in firing.Body.Instructions)
            {
                if (instruction.OpCode == OpCodes.Ldc_R4 && (float)instruction.Operand == 2f
                    && instruction.Next != null && (instruction.Next.OpCode == OpCodes.Ble_Un
                        || instruction.Next.OpCode == OpCodes.Ble_Un_S)) strictDelay = true;
                if (instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "betrayalWarning") warning = true;
                if (instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "betrayal") betrayal = true;
            }
            Check(strictDelay && warning && betrayal, "native delay and warning betrayal events are retained");
            Check(Calls(Method(player, "Update"), "PlayerController", "HandlePlayerInput"),
                "player Update postfix runs after both native gun input passes");
            int firingWrites = 0;
            MethodDefinition nativeGun = Method(player, "HandleGunFiringInternal");
            foreach (Instruction instruction in nativeGun.Body.Instructions)
            {
                MethodReference called = instruction.Operand as MethodReference;
                if (called != null && called.Name == "set_IsFiring") firingWrites++;
            }
            Check(firingWrites == 6 && Calls(nativeGun, "Gun", "Attack") && Calls(nativeGun, "Gun", "CeaseAttack")
                && Calls(nativeGun, "Gun", "ContinueAttack"), "final player fact includes attack release fake semi and continued branches");
            MethodDefinition create = Method(bank, "CreateProjectileFromBank");
            string[] expected = { "UnityEngine.Vector2", "System.Single", "System.String", "System.String",
                "System.Boolean", "System.Boolean", "System.Boolean" };
            bool bankSignature = create.Parameters.Count == expected.Length;
            if (bankSignature)
                for (int index = 0; index < expected.Length; index++)
                    bankSignature &= create.Parameters[index].ParameterType.FullName == expected[index];
            Check(bankSignature, "real bank overload includes spawnTransform string before three bool arguments");
            int itemLoads = 0;
            foreach (Instruction instruction in Method(shop, "BeginState").Body.Instructions)
            {
                FieldReference field = instruction.Operand as FieldReference;
                if (instruction.OpCode == OpCodes.Ldfld && field != null && field.Name == "m_itemControllers") itemLoads++;
            }
            Check(itemLoads >= 4, "native BeginState item reads can be scoped without replacing FSM state bodies");
            Check(Method(shop, "set_State").Parameters[0].ParameterType.IsNested,
                "native enum boxing needs conversion not a direct foreign enum unbox");
        }
        Assembly harmony = Assembly.LoadFrom(arguments[1]);
        Type tools = harmony.GetType("HarmonyLib.AccessTools", true);
        Check(tools.GetMethod("PropertyGetter", new Type[] { typeof(Type), typeof(string) }) != null
            && tools.GetMethod("PropertySetter", new Type[] { typeof(Type), typeof(string) }) != null,
            "installed Harmony supplies used property patch helpers");
        Console.WriteLine("BELLO_NATIVE_IL checks=" + checks + " failures=" + failures + " native=false");
        return failures == 0 ? 0 : 1;
    }
}
