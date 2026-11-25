using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

public static class ProjectileDestroyAudioNativeIlTests
{
    private static int checks, failures;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
    }

    private static bool NamedCall(CodeInstruction instruction, string name)
    {
        MethodInfo method = instruction.operand as MethodInfo;
        return method != null && method.Name == name
            && (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt);
    }

    private static List<CodeInstruction> Read(MethodBase method)
    {
        ILGenerator generator;
        return PatchProcessor.GetOriginalInstructions(method, out generator);
    }

    private static int Run(string productPath, string gameRoot)
    {
        Assembly native = Assembly.LoadFrom(Path.Combine(gameRoot, "EtG_Data/Managed/Assembly-CSharp.dll"));
        Assembly product = Assembly.LoadFrom(productPath);
        Type projectile = native.GetType("Projectile", true);
        Type sound = native.GetType("AkSoundEngine", true);
        Type gameManager = native.GetType("GameManager", true);
        Type plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        Type wire = product.GetType("EtgMultiplayer.ProjectileDestroyAudioWire", true);
        Type gameObject = Assembly.LoadFrom(Path.Combine(gameRoot, "EtG_Data/Managed/UnityEngine.CoreModule.dll"))
            .GetType("UnityEngine.GameObject", true);
        MethodInfo nativePost = AccessTools.Method(sound, "PostEvent", new[] { typeof(string), gameObject });
        MethodInfo destruction = AccessTools.Method(projectile, "HandleDestruction");
        ILGenerator generator;
        List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(destruction, out generator);
        int postIndex = original.FindIndex(instruction => instruction.Calls(nativePost));
        int destructionIndex = original.FindIndex(instruction => instruction.operand is FieldInfo
            && ((FieldInfo)instruction.operand).Name == "OnDestruction");
        int despawnIndex = original.FindIndex(instruction => NamedCall(instruction, "Despawn")
            && ((MethodInfo)instruction.operand).DeclaringType.Name == "SpawnManager");
        int audioIndex = original.FindIndex(instruction => Equals(instruction.operand,
            AccessTools.Field(gameManager, "AUDIO_ENABLED")));
        int emptyIndex = original.FindLastIndex(instruction => NamedCall(instruction, "IsNullOrEmpty"));
        Check(original.Count(instruction => instruction.Calls(nativePost)) == 1, "shipping HandleDestruction has one text PostEvent site");
        Check(destructionIndex >= 0 && destructionIndex < despawnIndex && despawnIndex < postIndex,
            "shipping OnDestruction and Despawn both precede original PostEvent");
        Check(audioIndex > despawnIndex && emptyIndex > audioIndex && emptyIndex < postIndex,
            "shipping AUDIO_ENABLED and nonempty-name gates follow Despawn and gate the sound");
        MethodInfo onDespawned = AccessTools.Method(projectile, "OnDespawned");
        MethodInfo cleanup = AccessTools.Method(projectile, "Cleanup");
        Check(Read(onDespawned).Any(instruction => instruction.Calls(cleanup))
            && Read(cleanup).Any(instruction => NamedCall(instruction, "set_Owner")
                || (instruction.opcode == OpCodes.Stfld && instruction.operand is FieldInfo
                    && ((FieldInfo)instruction.operand).Name == "Owner")),
            "shipping OnDespawned invokes Cleanup that clears Owner");

        MethodInfo transpiler = AccessTools.Method(plugin, "ProjectileDestroyAudioTranspiler");
        MethodInfo begin = AccessTools.Method(plugin, "BeginProjectileDestroyAudio");
        MethodInfo post = AccessTools.Method(plugin, "PostProjectileDestroyAudio");
        Type capture = begin.ReturnType;
        Check(capture.IsValueType && begin.IsStatic && begin.GetParameters().Length == 1
            && begin.GetParameters()[0].ParameterType == projectile,
            "capture is a method-local value returned for the real native Projectile");
        Check(post.IsStatic && post.ReturnType == nativePost.ReturnType
            && post.GetParameters().Select(parameter => parameter.ParameterType)
                .SequenceEqual(new[] { typeof(string), gameObject, capture }),
            "native PostEvent stack inputs and uint return are preserved with one additional capture local");
        List<CodeInstruction> output = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null,
            new object[] { original, generator })).ToList();
        Check(output.Count == original.Count + 4 && output[0].opcode == OpCodes.Ldarg_0
            && output[1].Calls(begin) && output[2].opcode == OpCodes.Stloc,
            "transpiler adds only local capture initialization plus one argument at the original Post site");
        LocalBuilder local = output[2].operand as LocalBuilder;
        Check(local != null && local.LocalType == capture
            && local.LocalIndex >= destruction.GetMethodBody().LocalVariables.Count,
            "capture local does not overwrite any shipping local slot");
        int outputIndex = 3;
        for (int originalIndex = 0; originalIndex < original.Count; originalIndex++)
        {
            CodeInstruction source = original[originalIndex];
            CodeInstruction target = output[outputIndex++];
            bool labels = source.labels.SequenceEqual(target.labels)
                && source.blocks.SequenceEqual(target.blocks);
            if (source.Calls(nativePost))
            {
                Check(labels && target.opcode == OpCodes.Ldloc && Equals(target.operand, local)
                    && output[outputIndex++].Calls(post),
                    "only the real original Post site loads its local and calls the wrapper");
            }
            else Check(labels && source.opcode == target.opcode && Equals(source.operand, target.operand),
                "original branch/operand/labels preserved at instruction " + originalIndex);
        }
        Check(output.Count(instruction => instruction.Calls(post)) == 1
            && !output.Any(instruction => instruction.Calls(nativePost)),
            "native single Post is replaced exactly once without adding another sound site");
        Check(Read(AccessTools.Method(plugin, "InstallProjectileHooks"))
            .Any(instruction => instruction.Calls(AccessTools.Method(plugin, "InstallProjectileDestroyAudioHooks"))),
            "real product projectile installer connects the capture hook");
        Check(Read(AccessTools.Method(plugin, "ClearProjectileState"))
            .Any(instruction => instruction.Calls(AccessTools.Method(plugin, "ClearProjectileDestroyAudio"))),
            "real product projectile reset connects audio lifecycle cleanup");
        List<CodeInstruction> postIl = Read(post);
        int realPost = postIl.FindIndex(instruction => instruction.Calls(nativePost));
        int build = postIl.FindIndex(instruction => NamedCall(instruction, "Build")
            && ((MethodInfo)instruction.operand).DeclaringType == wire);
        int broadcast = postIl.FindIndex(instruction => NamedCall(instruction, "BroadcastWorldPacket"));
        Check(realPost >= 0 && build > realPost && broadcast > build,
            "capture publishes wire only after the real native PostEvent returns");
        Check(postIl.FindIndex(instruction => NamedCall(instruction, "get_position")) < realPost,
            "capture samples the emitter position at the original Post site");
        Check(!Read(begin).Concat(postIl).Any(instruction => NamedCall(instruction, "CaptureAuthoredAudioEmitterOwner")
            || NamedCall(instruction, "get_Owner") || NamedCall(instruction, "get_activeInHierarchy")),
            "terminal capture does not require the retired Owner or old active emitter lease");
        Check(Read(AccessTools.Method(plugin, "RemoveHostProjectile")).All(instruction => !instruction.Calls(post)
            && !instruction.Calls(begin) && !(instruction.operand is MethodInfo
                && ((MethodInfo)instruction.operand).DeclaringType == wire)),
            "ordinary 0x31 removal is not an audio producer");
        List<CodeInstruction> consumer = Read(AccessTools.Method(plugin, "HandleProjectileDestroyAudio"));
        Check(consumer.Any(instruction => NamedCall(instruction, "RegisterGameObj"))
            && consumer.Any(instruction => NamedCall(instruction, "SetObjectPosition"))
            && consumer.Any(instruction => NamedCall(instruction, "PostEvent")
                && ((MethodInfo)instruction.operand).GetParameters().Length == 5),
            "receiver uses a registered positional emitter with an end-of-event callback");
        Check(!consumer.Any(instruction => NamedCall(instruction, "HandleDestruction")
            || NamedCall(instruction, "DieInAir") || NamedCall(instruction, "SpawnProjectile")
            || NamedCall(instruction, "SpawnBulletScript") || NamedCall(instruction, "ApplyDamage")),
            "receiver does not rerun destruction, damage, or the 18 native child projectiles");
        Type emitter = product.GetType("EtgMultiplayer.ProjectileDestroyAudioEmitter", true);
        Check(!Read(AccessTools.Method(emitter, "OnEnded")).Any(instruction => instruction.opcode == OpCodes.Call
            || instruction.opcode == OpCodes.Callvirt), "audio completion callback makes no Unity API call");
        Check(Read(AccessTools.Method(emitter, "OnDestroy")).Any(instruction => NamedCall(instruction, "Remove")),
            "normal emitter destruction removes its active-list reference");
        List<CodeInstruction> clear = Read(AccessTools.Method(plugin, "ClearProjectileDestroyAudio"));
        Check(clear.FindIndex(instruction => NamedCall(instruction, "RemoveAt"))
            < clear.FindIndex(instruction => NamedCall(instruction, "Destroy")),
            "domain clear detaches each active entry before invoking destruction");
        Check((byte)wire.GetField("Message", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue() == 0x67,
            "coordinated opcode is 0x67 and leaves forms 0x66 free");
        Check((string)wire.GetField("EventName", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue()
            == "Play_BOSS_lichC_zap_01", "the narrow event maps to the original Astral zap");

        Console.WriteLine("PROJECTILE_DESTROY_AUDIO_NATIVE_IL checks=" + checks + " failures=" + failures
            + " actualNativeIl=true nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }

    public static int Main(string[] arguments)
    {
        string[] directories = { Path.GetDirectoryName(arguments[0]), Path.Combine(arguments[1], "EtG_Data/Managed"),
            Path.Combine(arguments[1], "BepInEx/core") };
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            foreach (string directory in directories)
            {
                string path = Path.Combine(directory, new AssemblyName(request.Name).Name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try { return Run(arguments[0], arguments[1]); }
        catch (Exception error) { Console.WriteLine("HARNESS_ERROR " + error); return 2; }
    }
}
