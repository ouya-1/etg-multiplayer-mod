using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

public static class ProbePlatformIsolation
{
    private static readonly List<Type> guardedTypes = new List<Type>();
    private static int selfChecks;

    // Verify the complete replacement IL before invoking any negative-control API.
    public static void Verify(MethodInfo method, FieldInfo counter)
    {
        byte[] il = method.GetMethodBody().GetILAsByteArray();
        bool isBool = method.ReturnType == typeof(bool), isVoid = method.ReturnType == typeof(void);
        int expected = isBool ? 13 : (isVoid ? 12 : 17);
        if (il.Length != expected || il[0] != 0x7f || il[5] != 0x28 || il[10] != 0x26 || il[expected - 1] != 0x2a)
            throw new InvalidOperationException("Unblocked platform API: " + method.Name);
        FieldInfo actualCounter = method.Module.ResolveField(BitConverter.ToInt32(il, 1));
        MethodBase increment = method.Module.ResolveMethod(BitConverter.ToInt32(il, 6));
        if (actualCounter != counter || increment.DeclaringType != typeof(System.Threading.Interlocked)
            || increment.Name != "Increment" || increment.GetParameters().Length != 1
            || increment.GetParameters()[0].ParameterType != typeof(long).MakeByRefType())
            throw new InvalidOperationException("Invalid platform block counter");
        if (isBool && il[11] != 0x16) throw new InvalidOperationException("Platform API did not fail closed");
        if (!isBool && !isVoid)
        {
            if (il[11] != 0x7e) throw new InvalidOperationException("Invalid platform handle result");
            FieldInfo invalid = method.Module.ResolveField(BitConverter.ToInt32(il, 12));
            if (invalid.Name != "Invalid" || !invalid.IsStatic || invalid.DeclaringType != method.ReturnType
                || invalid.FieldType != method.ReturnType)
                throw new InvalidOperationException("Platform API did not return invalid handle");
        }
    }

    public static void Install(Assembly firstpass)
    {
        guardedTypes.Clear();
        selfChecks = 0;
        List<MethodInfo> checks = new List<MethodInfo>();
        foreach (string name in ProbePlatformPolicy.Types)
        {
            Type type = firstpass.GetType(name, true);
            FieldInfo counter = type.GetField(ProbePlatformPolicy.Counter);
            if (counter == null || counter.FieldType != typeof(long) || !counter.IsStatic)
                throw new InvalidOperationException("Missing preloaded platform guard");
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                if (ProbePlatformPolicy.Blocks(name, method.Name)) { Verify(method, counter); checks.Add(method); }
            guardedTypes.Add(type);
        }
        if (checks.Count != 39) throw new InvalidOperationException("Platform guard incomplete");
        foreach (MethodInfo method in checks)
        {
            ParameterInfo[] parameters = method.GetParameters();
            object[] args = new object[parameters.Length];
            for (int i = 0; i < args.Length; i++)
                args[i] = parameters[i].ParameterType.IsValueType ? Activator.CreateInstance(parameters[i].ParameterType) : null;
            object result = method.Invoke(null, args);
            if (method.ReturnType == typeof(bool) && !false.Equals(result))
                throw new InvalidOperationException("Platform negative control failed");
            selfChecks++;
        }
    }

    public static void Record(string output)
    {
        if (guardedTypes.Count != 2 || selfChecks != 39) throw new InvalidOperationException("Platform guard not installed");
        List<string> rows = new List<string> { "type\tblockedCalls", "selfChecks\t" + selfChecks };
        foreach (Type type in guardedTypes)
            rows.Add(type.FullName + "\t" + type.GetField(ProbePlatformPolicy.Counter).GetValue(null));
        File.WriteAllLines(Path.Combine(output, "platform-isolation.tsv"), rows.ToArray());
    }
}
