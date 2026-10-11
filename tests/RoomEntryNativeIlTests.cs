using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

internal static class RoomEntryNativeIlTests
{
    private static int checks, failures;
    private static MethodInfo patch;
    private static ILGenerator generator;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
    private static bool Member(CodeInstruction i, string type, string name)
    {
        MemberInfo member = i.operand as MemberInfo;
        return member != null && member.DeclaringType.FullName == type && member.Name == name;
    }
    private static List<CodeInstruction> Copy(List<CodeInstruction> original)
    {
        List<CodeInstruction> result = new List<CodeInstruction>();
        foreach (CodeInstruction i in original) result.Add(new CodeInstruction(i));
        return result;
    }
    private static List<CodeInstruction> Apply(List<CodeInstruction> body)
    { return new List<CodeInstruction>((IEnumerable<CodeInstruction>)patch.Invoke(null, new object[] { body, generator })); }
    private static void Reject(List<CodeInstruction> body, string name)
    {
        bool rejected = false;
        try { Apply(body); }
        catch (TargetInvocationException e) { rejected = e.InnerException is InvalidOperationException; }
        Check(rejected, name);
    }
    public static int Main(string[] args)
    {
        string managed = args[0], fixture = args[1], output = args[2];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            string name = new AssemblyName(e.Name).Name + ".dll";
            string file = Path.Combine(managed, name);
            if (!File.Exists(file)) file = Path.Combine(Path.GetDirectoryName(fixture), name);
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        Assembly fixtureAssembly = Assembly.LoadFrom(fixture);
        patch = fixtureAssembly.GetType("EtgMultiplayer.EtgMultiplayerPlugin").GetMethod("RemoteRoomEnteredPhysicsTranspiler");
        Assembly native = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
        MethodInfo entry = native.GetType("Dungeonator.RoomHandler").GetMethod("OnEntered", BindingFlags.Instance | BindingFlags.NonPublic);
        generator = new DynamicMethod("ReadOnlyRoomEntryShape", typeof(void), Type.EmptyTypes).GetILGenerator();
        List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(entry, generator);
        List<CodeInstruction> saved = Copy(original);
        List<CodeInstruction> result = Apply(original);
        Check(result.Count == original.Count + 4, "actual native body gains only a four-instruction gate");
        int gate = -1, active = -1, clears = 0, stores = 0;
        for (int i = 0; i < result.Count; i++)
        {
            if (Member(result[i], "EtgMultiplayer.EtgMultiplayerPlugin", "ShouldSkipRemoteRoomEntryPhysics")) gate = i - 2;
            if (Member(result[i], "Dungeonator.RoomHandler", "SetRoomActive")) active = i;
            if (Member(result[i], "PhysicsEngine", "ClearAllCachedTiles")) clears++;
            if (result[i].opcode == OpCodes.Stfld && Member(result[i], "PhysicsEngine", "TileMap")) stores++;
        }
        Check(gate == active + 2 && result[gate - 1].opcode == OpCodes.Pop,
            "actual native activation remains before the conditional selection gate");
        Check(clears == 2 && stores == 2, "actual native physics instructions are retained, not replaced or removed");
        Check(gate >= 0 && result[gate].opcode == OpCodes.Ldarg_0 && result[gate + 1].opcode == OpCodes.Ldarg_1
            && result[gate + 2].opcode == OpCodes.Call && result[gate + 3].opcode == OpCodes.Brtrue,
            "actual native gate tests exact room and player with remote-only branch");
        Label resume = (Label)result[gate + 3].operand;
        int continuation = result.FindIndex(delegate(CodeInstruction i) { return i.labels.Contains(resume); });
        Check(continuation > gate && Member(result[continuation], "GameManager", "get_Instance")
            && Member(result[continuation + 1], "GameManager", "get_CurrentLevelOverrideState"),
            "actual native continuation retains tutorial, visibility, encounter and room-event tail");
        bool identical = true, inputUnchanged = true;
        for (int i = 0; i < original.Count; i++)
        {
            CodeInstruction after = result[i < gate ? i : i + 4];
            if (after.opcode != original[i].opcode || !Object.Equals(after.operand, original[i].operand)) identical = false;
            if (original[i].labels.Count != saved[i].labels.Count || original[i].blocks.Count != saved[i].blocks.Count) inputUnchanged = false;
            for (int j = 0; j < original[i].labels.Count; j++) if (!original[i].labels[j].Equals(saved[i].labels[j])) inputUnchanged = false;
        }
        Check(identical, "every actual native opcode and operand preserves its original order");
        Check(inputUnchanged, "transpiler does not mutate source instruction metadata");
        int clear = original.FindIndex(delegate(CodeInstruction i) { return Member(i, "PhysicsEngine", "ClearAllCachedTiles"); });
        int store = original.FindIndex(delegate(CodeInstruction i) { return i.opcode == OpCodes.Stfld && Member(i, "PhysicsEngine", "TileMap"); });
        int current = original.FindIndex(delegate(CodeInstruction i) { return Member(i, "GameManager", "get_CurrentLevelOverrideState"); });
        List<CodeInstruction> mutant = Copy(original); mutant[active] = new CodeInstruction(OpCodes.Nop);
        Reject(mutant, "missing activation anchor rejected");
        mutant = Copy(original); mutant[current] = new CodeInstruction(OpCodes.Nop);
        Reject(mutant, "missing continuation anchor rejected");
        mutant = Copy(original); mutant[clear] = new CodeInstruction(OpCodes.Nop);
        Reject(mutant, "missing cache-clear branch rejected");
        mutant = Copy(original); mutant[store] = new CodeInstruction(OpCodes.Nop);
        Reject(mutant, "missing TileMap store rejected");
        mutant = Copy(original); mutant.Insert(current + 1, new CodeInstruction(original[current]));
        Reject(mutant, "duplicate continuation anchor rejected");
        mutant = Copy(original); mutant.Insert(active + 1, new CodeInstruction(original[active]));
        Reject(mutant, "duplicate activation anchor rejected");
        mutant = Copy(original); mutant.Insert(clear, new CodeInstruction(OpCodes.Call, typeof(Console).GetMethod("WriteLine", new Type[] { typeof(string) })));
        Reject(mutant, "unexpected side effect in selection region rejected");
        mutant = Copy(original); mutant[clear].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
        Reject(mutant, "exception scope crossing selection region rejected");
        mutant = Copy(original); Label interior = generator.DefineLabel(); mutant[clear].labels.Add(interior);
        mutant.Insert(0, new CodeInstruction(OpCodes.Br, interior));
        Reject(mutant, "outside branch bypassing gate rejected");
        mutant = Copy(original); interior = generator.DefineLabel(); mutant[clear].labels.Add(interior);
        mutant.Insert(0, new CodeInstruction(OpCodes.Switch, new Label[] { interior }));
        Reject(mutant, "outside switch bypassing gate rejected");
        List<string> dump = new List<string>();
        dump.Add("module=" + native.ManifestModule.ModuleVersionId + " methodToken=" + entry.MetadataToken);
        for (int i = 0; i < original.Count; i++) dump.Add(i + "\t" + original[i]);
        File.WriteAllLines(Path.Combine(output, "native-onentered-il.txt"), dump.ToArray());
        Console.WriteLine("ROOM-ENTRY-NATIVE-IL checks=" + checks + " failures=" + failures
            + " originalInstructions=" + original.Count + " nativeBodyReadOnly=true nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
