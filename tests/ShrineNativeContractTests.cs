using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class ShrineNativeContractTests
{
    private static int checks;
    private static int failures;
    private static readonly List<string> evidence = new List<string>();
    private static readonly HashSet<string> recorded = new HashSet<string>();

    private static void Check(string name, Action body)
    {
        checks++;
        try { body(); Console.WriteLine("PASS " + name); }
        catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + " :: " + e.Message); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static TypeDefinition Type(AssemblyDefinition assembly, string name)
    {
        TypeDefinition type = assembly.MainModule.Types.Single(t => t.Name == name);
        evidence.Add("TYPE " + assembly.Name.Name + " " + type.FullName);
        return type;
    }

    private static MethodDefinition Method(TypeDefinition type, string name, string result,
        params string[] parameters)
    {
        MethodDefinition method = type.Methods.Single(m => m.Name == name
            && m.ReturnType.FullName == result
            && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(parameters));
        Record(method);
        return method;
    }

    private static void Record(MethodDefinition method)
    {
        if (!recorded.Add(method.FullName)) return;
        evidence.Add("METHOD " + method.FullName);
        foreach (ParameterDefinition parameter in method.Parameters)
            evidence.Add("PARAM " + parameter.Index + " " + parameter.Name + " " + parameter.ParameterType.FullName);
        if (method.HasBody)
            foreach (Instruction instruction in method.Body.Instructions)
                evidence.Add(instruction.ToString());
    }

    private static int CallIndex(MethodDefinition method, string owner, string name)
    {
        for (int i = 0; i < method.Body.Instructions.Count; i++)
        {
            Instruction instruction = method.Body.Instructions[i];
            MethodReference called = instruction.Operand as MethodReference;
            if ((instruction.OpCode.Code == Code.Call || instruction.OpCode.Code == Code.Callvirt)
                && called != null && called.DeclaringType.Name == owner && called.Name == name) return i;
        }
        return -1;
    }

    private static int WriteIndex(MethodDefinition method, string owner, string name)
    {
        for (int i = 0; i < method.Body.Instructions.Count; i++)
        {
            Instruction instruction = method.Body.Instructions[i];
            FieldReference field = instruction.Operand as FieldReference;
            if (instruction.OpCode.Code == Code.Stfld && field != null
                && field.DeclaringType.Name == owner && field.Name == name) return i;
        }
        return -1;
    }

    private static MethodDefinition Conversation(TypeDefinition family)
    {
        MethodDefinition factory = Method(family, "HandleShrineConversation",
            "System.Collections.IEnumerator", "PlayerController");
        Require(!factory.IsStatic, "Conversation must be an instance iterator factory.");
        MethodReference constructor = factory.Body.Instructions
            .Where(i => i.OpCode.Code == Code.Newobj).Select(i => (MethodReference)i.Operand).Single();
        TypeDefinition iterator = family.NestedTypes.Single(t => t.FullName == constructor.DeclaringType.FullName);
        MethodDefinition move = Method(iterator, "MoveNext", "System.Boolean");
        Require(CallIndex(move, family.Name, "DoShrineEffect") >= 0, "Iterator must call native effect.");
        return move;
    }

    private static void Hook(MethodDefinition hook, params string[] parameterNames)
    {
        Require(hook.IsPublic && hook.IsStatic, "Hook must be public static.");
        Require(hook.Parameters.Select(p => p.Name).SequenceEqual(parameterNames), "Harmony parameter names.");
    }

    private static int Main(string[] args)
    {
        if (args.Length != 4) throw new ArgumentException("game-assembly product-assembly il-evidence expected-revision");
        byte expectedRevision = byte.Parse(args[3]);
        using (AssemblyDefinition game = AssemblyDefinition.ReadAssembly(args[0]))
        using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
        {
            TypeDefinition plugin = Type(product, "EtgMultiplayerPlugin");
            string[] families = { "ShrineController", "AdvancedShrineController",
                "BeholsterShrineController", "ChallengeShrineController" };
            string[] prefixes = { "ShrineSimpleEffectPrefix", "ShrineAdvancedEffectPrefix",
                "ShrineBeholsterEffectPrefix", "ShrineChallengeEffectPrefix" };
            for (int i = 0; i < families.Length; i++)
            {
                string familyName = families[i], prefixName = prefixes[i];
                Check(familyName + "-effect-hook", delegate
                {
                    TypeDefinition family = Type(game, familyName);
                    MethodDefinition effect = Method(family, "DoShrineEffect", "System.Void", "PlayerController");
                    Require(!effect.IsStatic, "Native effect must be an instance method.");
                    Hook(Method(plugin, prefixName, "System.Boolean", familyName, "PlayerController", "System.Object&"),
                        "__instance", "__0", "__state");
                });
                Check(familyName + "-use-count", delegate
                {
                    FieldDefinition field = Type(game, familyName).Fields.Single(f => f.Name == "m_useCount");
                    Require(!field.IsStatic && field.FieldType.FullName == "System.Int32", "Native use counter ABI.");
                    evidence.Add("FIELD " + field.FullName);
                });
                Check(familyName + "-conversation", delegate { Conversation(Type(game, familyName)); });
            }
            Check("advanced-native-cost-boundary", delegate
            {
                TypeDefinition advanced = Type(game, "AdvancedShrineController");
                Method(advanced, "CheckCosts", "System.Boolean", "PlayerController");
                MethodDefinition costs = Method(advanced, "CheckAndApplyCosts", "System.Boolean", "PlayerController");
                int check = CallIndex(costs, "AdvancedShrineController", "CheckCosts");
                int pay = CallIndex(costs, "ShrineCost", "ApplyCost");
                Require(check >= 0 && pay > check, "Actual costs follow native CheckCosts.");
                MethodDefinition effect = Method(advanced, "DoShrineEffect", "System.Void", "PlayerController");
                Require(CallIndex(effect, "AdvancedShrineController", "CheckAndApplyCosts") >= 0,
                    "Actual debit is inside DoShrineEffect.");
                Require(CallIndex(Conversation(advanced), "AdvancedShrineController", "CheckAndApplyCosts") < 0,
                    "Conversation does not directly debit before the effect prefix.");
                Hook(Method(plugin, "ShrineCostsPostfix", "System.Void", "AdvancedShrineController", "System.Boolean"),
                    "__instance", "__result");
            });
            Check("advanced-native-outer-bookkeeping", delegate
            {
                TypeDefinition advanced = Type(game, "AdvancedShrineController");
                MethodDefinition move = Conversation(advanced);
                int effect = CallIndex(move, advanced.Name, "DoShrineEffect");
                Require(WriteIndex(move, advanced.Name, "m_totalUseCount") > effect
                    && CallIndex(move, advanced.Name, "ResetForReuse") > effect,
                    "Native iterator advances total and reuse state after the patched effect.");
                Method(advanced, "ResetForReuse", "System.Void");
                Require(advanced.Fields.Single(f => f.Name == "m_totalUseCount").FieldType.FullName == "System.Int32"
                    && advanced.Fields.Single(f => f.Name == "CanBeReused").FieldType.FullName == "System.Boolean",
                    "Native outer bookkeeping ABI.");
            });
            Check("beholster-native-outer-bookkeeping", delegate
            {
                TypeDefinition beholster = Type(game, "BeholsterShrineController");
                MethodDefinition move = Conversation(beholster);
                Require(CallIndex(move, beholster.Name, "ResetForReuse") > CallIndex(move, beholster.Name, "DoShrineEffect"),
                    "Beholster iterator resets reuse after native effect.");
                Method(beholster, "ResetForReuse", "System.Void");
                Method(beholster, "CheckCanBeUsed", "System.Boolean", "PlayerController");
            });
            Check("beholster-native-shared-read-sites", delegate
            {
                TypeDefinition beholster = Type(game, "BeholsterShrineController");
                int[] flags = Type(game, "GungeonFlags").Fields
                    .Where(field => field.Name.StartsWith("SHRINE_BEHOLSTER_GUN_"))
                    .OrderBy(field => field.Name).Select(field => Convert.ToInt32(field.Constant)).ToArray();
                Require(flags.Length == 6 && flags.SequenceEqual(Enumerable.Range(flags[0], 6)),
                    "Six contiguous native flag values are required by the mask mapping.");
                FieldDefinition saved = Type(game, "GameStatsManager").Fields.Single(field => field.Name == "m_flags");
                Require(saved.IsPublic && !saved.IsStatic
                    && saved.FieldType.FullName == "System.Collections.Generic.HashSet`1<GungeonFlags>",
                    "Host initialization reads the real personal flag collection.");
                foreach (string name in new[] { "NeedsGun", "DoShrineEffect", "UpdateSpriteVisibility" })
                {
                    MethodDefinition method = beholster.Methods.Single(candidate => candidate.Name == name);
                    Record(method);
                    Instruction[] reads = method.Body.Instructions.Where(instruction =>
                        instruction.Operand is MethodReference
                        && ((MethodReference)instruction.Operand).DeclaringType.Name == "GameStatsManager"
                        && ((MethodReference)instruction.Operand).Name == "GetFlag").ToArray();
                    Require(reads.Length == 6 && reads.All(instruction => instruction.Previous.OpCode.Code == Code.Ldc_I4)
                        && reads.Select(instruction => (int)instruction.Previous.Operand).SequenceEqual(flags),
                        name + " must read exactly the six recipe flags, not unrelated progress.");
                }
            });
            Check("beholster-native-donation-reward-order", delegate
            {
                TypeDefinition beholster = Type(game, "BeholsterShrineController");
                MethodDefinition donation = Method(beholster, "SetFlagForID", "System.Void", "System.Int32");
                Instruction[] writes = donation.Body.Instructions.Where(instruction =>
                    instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "SetFlag").ToArray();
                Require(writes.Length == 6 && writes.All(instruction => instruction.Previous.OpCode.Code == Code.Ldc_I4_1)
                    && CallIndex(donation, beholster.Name, "UpdateSpriteVisibility")
                        > donation.Body.Instructions.IndexOf(writes.Last()),
                    "Native donation sets its flag and immediately refreshes visibility.");
                MethodDefinition effect = Method(beholster, "DoShrineEffect", "System.Void", "PlayerController");
                Instruction[] rewards = effect.Body.Instructions.Where(instruction =>
                    instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).DeclaringType.Name == "LootEngine"
                    && ((MethodReference)instruction.Operand).Name == "TryGiveGunToPlayer").ToArray();
                Require(rewards.Length == 6 && rewards.All(instruction =>
                    instruction.Previous.Previous.OpCode.Code == Code.Ldarg_1),
                    "All six native gun awards use the interacting player.");
                Require(CallIndex(effect, beholster.Name, "SetFlagForID") < CallIndex(effect, "GameStatsManager", "GetFlag")
                    && CallIndex(effect, beholster.Name, "HandleShrineCompletionVisuals")
                        > effect.Body.Instructions.IndexOf(rewards.Last())
                    && CallIndex(effect, "MonoBehaviour", "StartCoroutine")
                        < WriteIndex(effect, beholster.Name, "m_useCount"),
                    "Donation precedes recipe count; native awards precede completion and spent bookkeeping.");
                Instruction threshold = effect.Body.Instructions.First(instruction => instruction.OpCode.Code == Code.Ldc_I4_6);
                Instruction alternative = threshold.Next.Operand as Instruction;
                int destroy = CallIndex(effect, "GunInventory", "DestroyCurrentGun");
                Require((threshold.Next.OpCode.Code == Code.Bne_Un || threshold.Next.OpCode.Code == Code.Bne_Un_S)
                    && alternative != null && effect.Body.Instructions.IndexOf(alternative) < destroy
                    && effect.Body.Instructions.IndexOf(alternative) > WriteIndex(effect, beholster.Name, "m_useCount"),
                    "Exactly six enters completion; the alternate branch destroys the current gun.");
            });
            Check("beholster-native-completion-iterator", delegate
            {
                TypeDefinition beholster = Type(game, "BeholsterShrineController");
                MethodDefinition factory = Method(beholster, "HandleShrineCompletionVisuals", "System.Collections.IEnumerator");
                MethodReference constructor = factory.Body.Instructions
                    .Where(instruction => instruction.OpCode.Code == Code.Newobj)
                    .Select(instruction => (MethodReference)instruction.Operand).Single();
                TypeDefinition iterator = beholster.NestedTypes.Single(candidate => candidate.FullName == constructor.DeclaringType.FullName);
                FieldDefinition owner = iterator.Fields.Single(field => !field.IsStatic && field.FieldType.FullName == beholster.FullName);
                Require(WriteIndex(factory, iterator.Name, owner.Name) >= 0, "Iterator factory binds the shrine owner.");
                MethodDefinition move = Method(iterator, "MoveNext", "System.Boolean");
                Instruction[] waits = move.Body.Instructions.Where(instruction => instruction.OpCode.Code == Code.Newobj
                    && ((MethodReference)instruction.Operand).DeclaringType.FullName == "UnityEngine.WaitForSeconds").ToArray();
                Require(waits.Length == 6 && waits.All(instruction => instruction.Previous.OpCode.Code == Code.Ldc_R4)
                    && waits.Select(instruction => (float)instruction.Previous.Operand)
                        .SequenceEqual(new[] { 0.5f, 0.2f, 0.2f, 0.2f, 0.2f, 0.2f }),
                    "Completion retains the first 0.5s and five subsequent 0.2s waits.");
                Instruction[] clears = move.Body.Instructions.Where(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).DeclaringType.Name == "GameStatsManager"
                    && ((MethodReference)instruction.Operand).Name == "SetFlag").ToArray();
                Require(clears.Length == 6 && clears.All(instruction => instruction.Previous.OpCode.Code == Code.Ldc_I4_0),
                    "Completion clears, rather than grants, six flags.");
                int firstFlag = Convert.ToInt32(Type(game, "GungeonFlags").Fields
                    .Single(field => field.Name == "SHRINE_BEHOLSTER_GUN_01").Constant);
                Require(clears.Select(instruction => (int)instruction.Previous.Previous.Operand)
                    .SequenceEqual(Enumerable.Range(firstFlag, 6)), "Completion clears the six recipe bits in native order.");
                int sound = CallIndex(move, "AkSoundEngine", "PostEvent");
                Require(sound >= 0 && sound < move.Body.Instructions.IndexOf(waits[0]), "Native accept sound starts before waiting.");
                for (int slot = 0; slot < 6; slot++)
                {
                    int clear = move.Body.Instructions.IndexOf(clears[slot]);
                    int next = slot < 5 ? move.Body.Instructions.IndexOf(waits[slot + 1]) : move.Body.Instructions.Count;
                    Require(move.Body.Instructions.IndexOf(waits[slot]) < clear
                        && move.Body.Instructions.Skip(clear + 1).Take(next - clear - 1).Any(instruction =>
                            instruction.Operand is MethodReference
                            && ((MethodReference)instruction.Operand).Name == "UpdateSpriteVisibility"),
                        "Each native clear follows its wait and refreshes before the next wait.");
                }
            });
            Check("beholster-product-hook-signatures", delegate
            {
                Hook(Method(plugin, "BeholsterRecipeReadyPrefix", "System.Boolean", "System.Boolean&"), "__result");
                Hook(Method(plugin, "BeholsterReadFlag", "System.Boolean", "GameStatsManager", "GungeonFlags",
                    "BeholsterShrineController"), "stats", "flag", "shrine");
                Hook(Method(plugin, "BeholsterClearFlag", "System.Void", "GameStatsManager", "GungeonFlags",
                    "System.Boolean", "BeholsterShrineController"), "stats", "flag", "value", "shrine");
                Hook(Method(plugin, "BeholsterCompletionPostfix", "System.Void", "BeholsterShrineController"), "__instance");
                Hook(Method(plugin, "BeholsterFlagTranspiler", "System.Collections.Generic.IEnumerable`1<HarmonyLib.CodeInstruction>",
                    "System.Collections.Generic.IEnumerable`1<HarmonyLib.CodeInstruction>", "System.Reflection.MethodBase"),
                    "original", "__originalMethod");
            });
            Check("beholster-product-installation", delegate
            {
                MethodDefinition install = plugin.Methods.Single(method => method.Name == "InstallShrineHooks");
                string[] names = install.Body.Instructions.Where(instruction => instruction.OpCode.Code == Code.Ldstr)
                    .Select(instruction => (string)instruction.Operand).ToArray();
                Require(new[] { "NeedsGun", "DoShrineEffect", "UpdateSpriteVisibility", "CheckCanBeUsed",
                    "HandleShrineCompletionVisuals", "BeholsterFlagTranspiler", "BeholsterRecipeReadyPrefix",
                    "BeholsterCompletionPostfix" }.All(name => names.Contains(name))
                    && CallIndex(install, "AccessTools", "EnumeratorMoveNext") >= 0,
                    "Product installation includes exact Beholster methods and native completion MoveNext.");
            });
            Check("simple-native-gun-rejection", delegate
            {
                MethodDefinition effect = Method(Type(game, "ShrineController"), "DoShrineEffect",
                    "System.Void", "PlayerController");
                Require(CallIndex(effect, "PickupObject", "CanActuallyBeDropped") >= 0
                    && WriteIndex(effect, "ShrineController", "m_useCount") >= 0,
                    "Native nondroppable-gun path observes eligibility and releases its use count.");
                Require(Type(game, "Gun").BaseType.Name == "PickupObject", "Native gun eligibility inheritance.");
                Method(Type(game, "PickupObject"), "CanActuallyBeDropped", "System.Boolean", "PlayerController");
            });
            Check("challenge-native-room-boundary", delegate
            {
                TypeDefinition challenge = Type(game, "ChallengeShrineController");
                Require(challenge.Fields.Single(f => f.Name == "m_parentRoom").FieldType.Name == "RoomHandler",
                    "Challenge registration field ABI.");
                MethodDefinition effect = Method(challenge, "DoShrineEffect", "System.Void", "PlayerController");
                Require(CallIndex(effect, "RoomHandler", "SealRoom") >= 0, "Challenge native room mutation exists.");
            });
            Check("blank-native-hook", delegate
            {
                Method(Type(game, "AdvancedShrineController"), "OnBlank", "System.Void");
                Hook(Method(plugin, "BlankShrinePrefix", "System.Boolean", "AdvancedShrineController", "System.Object&"),
                    "__instance", "__state");
            });
            Check("shared-postfix-finalizer-hook", delegate
            {
                Hook(Method(plugin, "ShrineEffectPostfix", "System.Void", "System.Object"), "__state");
                Hook(Method(plugin, "ShrineEffectFinalizer", "System.Exception", "System.Exception", "System.Object"),
                    "__exception", "__state");
            });
            Check("native-iterator-wrapper-hook", delegate
            {
                Hook(Method(plugin, "ShrineConversationPostfix", "System.Void",
                    "UnityEngine.Component", "System.Collections.IEnumerator&"), "__instance", "__result");
            });
            string[] spawnNames = { "SpawnTotallyRandomChest", "SpawnRewardChestAt", "SpawnRoomClearChestAt" };
            string[] chestHooks = { "ShrineRngChestPrefix", "ShrineRewardChestPrefix", "ShrineRoomClearChestPrefix" };
            for (int i = 0; i < spawnNames.Length; i++)
            {
                string spawnName = spawnNames[i], chestHook = chestHooks[i];
                Check("native-" + spawnName, delegate
                {
                    MethodDefinition spawn = Type(game, "RewardManager").Methods.Single(m => m.Name == spawnName
                        && m.Parameters.Any(p => p.Name == "position" && p.ParameterType.FullName == "IntVector2")
                        && (spawnName == "SpawnRewardChestAt" || m.Parameters.Count == 1));
                    Record(spawn);
                    Require(spawn.ReturnType.Name == "Chest" && !spawn.IsStatic, "Native chest spawn return ABI.");
                    Hook(Method(plugin, chestHook, "System.Boolean", "IntVector2"), "position");
                });
            }
            Check("product-protocol-revision", delegate
            {
                FieldDefinition revision = Type(product, "WireProtocol").Fields.Single(f => f.Name == "Revision");
                Require(revision.HasConstant && Convert.ToByte(revision.Constant) == expectedRevision, "Explicit candidate wire revision.");
                FieldDefinition size = Type(product, "ShrineRules").Fields.Single(field => field.Name == "StateSize");
                Require(size.HasConstant && Convert.ToInt32(size.Constant) == 31, "State includes shared recipe and completion revisions.");
            });
            Check("product-full-dispatch", delegate
            {
                MethodDefinition client = plugin.Methods.Single(m => m.Name == "HandleWorldPacket");
                MethodDefinition host = plugin.Methods.Single(m => m.Name == "HandleClientWorldPacket");
                Record(client); Record(host);
                Require(CallIndex(client, plugin.Name, "HandleShrineStatePacket") >= 0
                    && CallIndex(client, plugin.Name, "HandleShrineUseRelayPacket") >= 0
                    && CallIndex(host, plugin.Name, "HandleShrineUsePacket") >= 0,
                    "Whole product dispatch reaches the tested shrine handlers.");
            });
            Check("product-whole-hook-installation", delegate
            {
                MethodDefinition install = plugin.Methods.Single(m => m.Name == "InstallShrineHooks");
                MethodDefinition patch = plugin.Methods.Single(m => m.Name == "PatchShrineEffect");
                Record(install); Record(patch);
                Require(CallIndex(install, plugin.Name, "PatchShrineEffect") >= 0
                    && CallIndex(patch, "Harmony", "Patch") >= 0, "Actual product installs Harmony hooks.");
            });
        }
        File.WriteAllLines(args[2], evidence);
        Console.WriteLine("SHRINE-NATIVE-CONTRACT checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=False");
        return failures == 0 ? 0 : 1;
    }
}
