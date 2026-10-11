using System;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class AuthoredAudioPoseNativeContractTests
{
    private static readonly List<AssemblyDefinition> assemblies = new List<AssemblyDefinition>();
    private static int checks, failures;
    private static TypeDefinition Type(string name)
    {
        TypeDefinition found = null;
        foreach (var assembly in assemblies)
            foreach (var type in assembly.MainModule.Types)
                if (type.FullName == name)
                {
                    if (found != null) throw new Exception("Ambiguous type " + name);
                    found = type;
                }
        if (found == null) throw new Exception("Missing type " + name);
        return found;
    }
    private static MethodDefinition Method(string type, string name, params string[] parameters)
    {
        MethodDefinition found = null;
        foreach (var method in Type(type).Methods)
        {
            if (method.Name != name || method.Parameters.Count != parameters.Length) continue;
            bool match = true;
            for (int i = 0; i < parameters.Length; i++)
                match &= method.Parameters[i].ParameterType.FullName == parameters[i];
            if (!match) continue;
            if (found != null) throw new Exception("Ambiguous method " + name);
            found = method;
        }
        if (found == null || !found.HasBody) throw new Exception("Missing managed body " + type + "." + name);
        return found;
    }
    private static int Call(MethodDefinition method, string type, string name)
    {
        int offset = -1;
        foreach (var instruction in method.Body.Instructions)
        {
            var target = instruction.Operand as MethodReference;
            if (target == null || target.DeclaringType.FullName != type || target.Name != name) continue;
            if (offset >= 0) throw new Exception("Duplicate boundary call " + name);
            if (instruction.OpCode != OpCodes.Call && instruction.OpCode != OpCodes.Callvirt)
                throw new Exception("Not a call " + name);
            offset = instruction.Offset;
        }
        return offset;
    }
    private static void Require(bool condition) { if (!condition) throw new Exception("contract mismatch"); }
    private static void Test(string name, Action body)
    {
        checks++;
        try { body(); Console.WriteLine("PASS " + name); }
        catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + " " + e.Message); }
    }
    private static void Dump(MethodDefinition method)
    {
        Console.WriteLine("METHOD " + method.FullName + " token=" + method.MetadataToken.ToInt32()
            + " assembly=" + method.Module.Name);
        foreach (var instruction in method.Body.Instructions)
            Console.WriteLine("IL " + instruction);
    }
    public static int Main(string[] paths)
    {
        try
        {
            foreach (string path in paths) assemblies.Add(AssemblyDefinition.ReadAssembly(path));
            const string go = "UnityEngine.GameObject", vector = "UnityEngine.Vector3";
            var post = Method("AkSoundEngine", "PostEvent", "System.String", go);
            Dump(post);
            Test("post-exact-prehook-native-callback-order", delegate {
                int id = Call(post, "AkSoundEngine", "GetAkGameObjectID");
                int pre = Call(post, "AkSoundEngine", "PreGameObjectAPICall");
                int native = Call(post, "AkSoundEnginePINVOKE", "CSharp_PostEvent__SWIG_11");
                int callback = Call(post, "AkCallbackManager", "SetLastAddedPlayingID");
                Require(post.IsStatic && post.ReturnType.FullName == "System.UInt32"
                    && post.Body.ExceptionHandlers.Count == 0 && id >= 0 && id < pre && pre < native && native < callback);
            });
            var query = Method("AkSoundEngine", "GetPosition", go, "AkTransform");
            Dump(query);
            Test("query-is-native-readback-without-prehook-or-render-fence", delegate {
                Require(Call(query, "AkSoundEnginePINVOKE", "CSharp_GetPosition") >= 0
                    && Call(query, "AkSoundEngine", "PreGameObjectAPICall") < 0
                    && Call(query, "AkSoundEngine", "RenderAudio") < 0);
            });
            string[][] signatures = {
                new[] { go, "System.Single", "System.Single", "System.Single", "System.Single",
                    "System.Single", "System.Single", "System.Single", "System.Single", "System.Single" },
                new[] { go, "UnityEngine.Transform" },
                new[] { go, vector, vector, vector }
            };
            int overloads = 0;
            foreach (var m in Type("AkSoundEngine").Methods) if (m.Name == "SetObjectPosition") overloads++;
            Test("exactly-three-position-overloads", delegate { Require(overloads == 3); });
            for (int i = 0; i < signatures.Length; i++)
            {
                var method = Method("AkSoundEngine", "SetObjectPosition", signatures[i]);
                Dump(method);
                Test("position-overload-" + i + "-direct-native-command", delegate {
                    Require(method.IsStatic && method.ReturnType.FullName == "AKRESULT"
                        && method.Body.ExceptionHandlers.Count == 0
                        && Call(method, "AkSoundEngine", "GetAkGameObjectID") >= 0
                        && Call(method, "AkSoundEnginePINVOKE", "CSharp_SetObjectPosition") >= 0
                        && Call(method, "AkSoundEngine", "PreGameObjectAPICall") < 0);
                });
            }
            var awake = Method("AkGameObj", "Awake");
            var registration = Method("AkGameObj", "Register");
            var update = Method("AkGameObj", "Update");
            var position = Method("AkGameObj", "GetPosition");
            var enable = Method("AkGameObj", "OnEnable");
            Dump(awake); Dump(registration); Dump(update); Dump(position); Dump(enable);
            Test("awake-registers-before-position-command", delegate {
                int register = Call(awake, "AkGameObj", "Register");
                Require(register >= 0 && register < Call(awake, "AkSoundEngine", "SetObjectPosition")
                    && Call(registration, "AkSoundEngine", "RegisterGameObj") >= 0);
            });
            Test("position-reads-offset-and-rotation-before-projection", delegate {
                bool offset = false, projected = false;
                foreach (var instruction in position.Body.Instructions)
                {
                    var field = instruction.Operand as FieldReference;
                    var call = instruction.Operand as MethodReference;
                    if (field != null && field.Name == "m_positionOffsetData") offset = true;
                    if (call != null && call.Name == "WithZ") projected = true;
                }
                Require(offset && projected && Call(position, "UnityEngine.Quaternion", "op_Multiply") >= 0);
            });
            Test("forward-and-up-are-virtual-no-reinvocation-assumption", delegate {
                Require(Method("AkGameObj", "GetForward").IsVirtual && Method("AkGameObj", "GetUpward").IsVirtual);
            });
            Test("static-guard-and-update-command-exist", delegate {
                bool staticGuard = false;
                foreach (var instruction in enable.Body.Instructions)
                {
                    var field = instruction.Operand as FieldReference;
                    if (field != null && field.Name == "isStaticObject") staticGuard = true;
                }
                Require(staticGuard && Call(update, "AkSoundEngine", "SetObjectPosition") >= 0);
            });
        }
        catch (Exception e) { failures++; Console.WriteLine("FAIL setup " + e); }
        finally { foreach (var assembly in assemblies) assembly.Dispose(); }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
        return failures == 0 && checks == 10 ? 0 : 1;
    }
}
