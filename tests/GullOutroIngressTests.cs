using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class GullOutroIngressTests
{
    private static int checks, failures;
    private static readonly BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private static string game;
    private static MethodInfo complete, encode, wrap;
    private static Type frameType, partType;
    private static byte revision, scope;

    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + name); }
    }

    private static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name + ".dll";
        foreach (string folder in new[] { "EtG_Data/Managed", "BepInEx/core" })
        {
            string path = Path.Combine(game, folder, name);
            if (File.Exists(path)) return Assembly.LoadFrom(path);
        }
        return null;
    }

    private static bool Accepted(byte[] packet)
    {
        return (bool)complete.Invoke(null, new object[] { packet });
    }

    private static byte[] Envelope(byte[] packet)
    {
        return (byte[])wrap.Invoke(null, new object[] {
            packet, scope, (ushort)1, (uint)42,
            new Guid("764b8695-d4db-423f-8aa9-67aa6fa4a6ab"), (uint)1 });
    }

    private static byte[][] Packets(ushort owner, int count)
    {
        object frame = Activator.CreateInstance(frameType);
        frameType.GetField("Enemy").SetValue(frame, owner);
        frameType.GetField("Sequence").SetValue(frame, (uint)1);
        Array parts = Array.CreateInstance(partType, count);
        for (int i = 0; i < count; i++)
        {
            object part = Activator.CreateInstance(partType);
            partType.GetField("Id").SetValue(part, (byte)i);
            partType.GetField("Flags").SetValue(part, (byte)1);
            partType.GetField("Collection").SetValue(part, (uint)1);
            parts.SetValue(part, i);
        }
        frameType.GetField("Parts").SetValue(frame, parts);
        return (byte[][])encode.Invoke(null, new object[] { frame, revision });
    }

    private static void Test(string dll)
    {
        Assembly assembly = Assembly.LoadFrom(dll);
        Type plugin = assembly.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        Type wire = assembly.GetType("EtgMultiplayer.WireProtocol", true);
        Type gull = assembly.GetType("EtgMultiplayer.GullOutroWire", true);
        Type codec = assembly.GetType("EtgMultiplayer.EnvelopeCodec", true);
        frameType = gull.GetNestedType("Frame");
        partType = gull.GetNestedType("Part");
        encode = gull.GetMethod("Encode", Static);
        wrap = codec.GetMethod("Write", Static);
        complete = plugin.GetMethod("IsCompletePacket", Static);
        MethodInfo world = plugin.GetMethod("IsWorldPayload", Static);
        revision = (byte)wire.GetField("Revision").GetRawConstantValue();
        scope = (byte)wire.GetField("ScopeFloor").GetRawConstantValue();
        Check((bool)world.Invoke(null, new object[] { (byte)0xB7 }), "Gull world whitelist admits B7");
        Check(!(bool)world.Invoke(null, new object[] { (byte)0xFE }), "unknown world type rejected");
        foreach (ushort owner in new ushort[] { 0, ushort.MaxValue })
        {
            foreach (int count in new[] { 0, 102 })
            {
                byte[][] packets = Packets(owner, count);
                Check(packets != null && packets.Length == (count == 0 ? 1 : 5), "real encoder chunk count");
                if (packets == null) continue;
                foreach (byte[] packet in packets)
                {
                    Check(Accepted(packet), "actual inner validator accepts owner=" + owner);
                    byte[] envelope = Envelope(packet);
                    Check(Accepted(envelope), "actual envelope admits Gull owner=" + owner);
                    Check(!Accepted(envelope.Take(envelope.Length - 1).ToArray()), "truncated envelope rejected");
                    Check(!Accepted(envelope.Concat(new byte[] { 0 }).ToArray()), "trailing envelope rejected");
                    byte[] bad = (byte[])packet.Clone();
                    Array.Clear(bad, 8, 4);
                    Check(!Accepted(Envelope(bad)), "invalid inner sequence rejected through envelope");
                    bad = (byte[])packet.Clone();
                    bad[7] = (byte)(revision - 1);
                    Check(!Accepted(Envelope(bad)), "old inner revision rejected through envelope");
                }
            }
        }
        Console.WriteLine("GULL-INGRESS checks=" + checks + " failures=" + failures);
    }

    private static void Mutate(string input, string output, string mutation)
    {
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(input))
        {
            TypeDefinition plugin = assembly.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
            if (mutation == "missing-whitelist")
            {
                MethodDefinition method = plugin.Methods.Single(m => m.Name == "IsWorldPayload");
                Instruction target = method.Body.Instructions.Single(i =>
                    i.OpCode == OpCodes.Ldc_I4 && (int)i.Operand == 0xB7);
                target.Operand = 0xFE;
            }
            else if (mutation == "skip-inner-validation")
            {
                MethodDefinition method = plugin.Methods.Single(m => m.Name == "IsCompleteWorldEnvelope");
                Instruction target = method.Body.Instructions.Single(i =>
                    i.OpCode == OpCodes.Call && ((MethodReference)i.Operand).Name == "IsCompletePacket");
                target.OpCode = OpCodes.Pop;
                target.Operand = null;
                method.Body.GetILProcessor().InsertAfter(target, Instruction.Create(OpCodes.Ldc_I4_1));
            }
            else throw new ArgumentException("Unknown mutation");
            assembly.Write(output);
        }
    }

    public static int Main(string[] args)
    {
        try
        {
            if (args[0] == "mutate") { Mutate(args[1], args[2], args[3]); return 0; }
            game = args[2];
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            Test(args[1]);
            return failures == 0 ? 0 : 1;
        }
        catch (Exception error) { Console.WriteLine("HARNESS-ERROR " + error); return 2; }
    }
}
