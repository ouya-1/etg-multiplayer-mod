using System;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class AuthoredAudioNativeIlTests
{
    public static int Main(string[] paths)
    {
        var assemblies = new List<AssemblyDefinition>();
        int failures = 0;
        try
        {
            for (int index = 0; index < 2; index++) assemblies.Add(AssemblyDefinition.ReadAssembly(paths[index]));
            ModuleDefinition game = assemblies.Find(assembly => assembly.MainModule.GetType("AIActor") != null).MainModule;
#if ENEMY_AUDIO_R3
            EnemyAudioR3NativeIlTests.Run(game, assemblies[1].MainModule, paths[2]);
#endif
            foreach (var edge in new[] {
                new[] { "AIActor", "InitializeCallbacks", "HandleAnimationEvent" },
                new[] { "AIActor", "HandleAnimationEvent", "finishedSpawning" },
                new[] { "AIActor", "HandleAnimationEvent", "CollideWithOthers" },
                new[] { "tk2dSpriteAnimator", "Play", "OnPlayAnimationCalled" },
                new[] { "tk2dSpriteAnimator", "OnAnimationCompleted", "AnimationCompleted" },
                new[] { "AIAnimator", "Start", "AnimationCompleted" },
                new[] { "AIAnimator", "AnimationCompleted", "PlayClip" },
                new[] { "TankTreaderController", "Start", "OnGuyAnimation" },
                new[] { "KeybulletFleeBehavior", "OnAnimationCompleted", "EraseFromExistence" } })
            {
                bool found = false;
                foreach (MethodDefinition method in game.GetType(edge[0]).Methods)
                    if (method.Name == edge[1] && method.HasBody)
                        foreach (Instruction instruction in method.Body.Instructions)
                        {
                            MemberReference member = instruction.Operand as MemberReference;
                            if (member != null && member.Name == edge[2]) found = true;
                        }
                if (!found) throw new Exception("Missing native animation edge " + string.Join("/", edge));
            }
            string[] types = { "tk2dSpriteAnimator", "tk2dSpriteAnimator", "AIActor", "AudioAnimatorListener" };
            string[] methods = { "ProcessEvents", "WarpClipToLocalTime", "HandleAnimationEvent", "HandleAnimationEvent" };
            string[][] parameters = {
                new[] { "System.Int32", "System.Int32", "System.Int32" },
                new[] { "tk2dSpriteAnimationClip", "System.Single", "System.Boolean" },
                new[] { "tk2dSpriteAnimator", "tk2dSpriteAnimationClip", "System.Int32" },
                new[] { "tk2dSpriteAnimator", "tk2dSpriteAnimationClip", "System.Int32" }
            };
            for (int site = 0; site < types.Length; site++)
            {
                var found = new List<MethodDefinition>();
                foreach (var assembly in assemblies)
                    foreach (var type in assembly.MainModule.Types)
                        if (type.FullName == types[site])
                            foreach (var method in type.Methods)
                                if (method.Name == methods[site]) found.Add(method);
                if (found.Count != 1) throw new Exception("Native site ambiguous or missing: " + methods[site]);
                MethodDefinition body = found[0];
                if (body.IsStatic || !body.HasBody || body.ReturnType.FullName != "System.Void"
                    || body.Parameters.Count != 3) throw new Exception("Native signature drift: " + methods[site]);
                for (int i = 0; i < 3; i++)
                    if (body.Parameters[i].ParameterType.FullName != parameters[site][i])
                        throw new Exception("Native parameter drift: " + methods[site]);
                int calls = 0, offset = -1;
                foreach (var instruction in body.Body.Instructions)
                {
                    var target = instruction.Operand as MethodReference;
                    if (target == null || target.DeclaringType.FullName != "AkSoundEngine" || target.Name != "PostEvent") continue;
                    if (instruction.OpCode != OpCodes.Call || target.HasThis || target.Parameters.Count != 2
                        || target.ReturnType.FullName != "System.UInt32"
                        || target.Parameters[0].ParameterType.FullName != "System.String"
                        || target.Parameters[1].ParameterType.FullName != "UnityEngine.GameObject")
                        throw new Exception("Native PostEvent overload drift: " + methods[site]);
                    calls++; offset = instruction.Offset;
                }
                if (calls != 1) throw new Exception("Expected exactly one native call: " + methods[site]);
                Console.WriteLine("PASS native-site-" + (site + 1) + " method=" + body.FullName
                    + " assembly=" + body.Module.Name + " token=" + body.MetadataToken.ToInt32() + " callOffset=" + offset);
                if (types[site] == "AudioAnimatorListener")
                {
                    int starts = 0, delegates = 0, directCalls = 0;
                    foreach (var method in body.DeclaringType.Methods)
                    {
                        if (method.Name != "Start" || !method.HasBody) continue;
                        starts++;
                        foreach (var instruction in method.Body.Instructions)
                        {
                            var target = instruction.Operand as MethodReference;
                            if (target == null || target.FullName != body.FullName) continue;
                            if (instruction.OpCode == OpCodes.Ldftn) delegates++;
                            if (instruction.OpCode == OpCodes.Call) directCalls++;
                        }
                    }
                    if (starts != 1 || delegates != 1 || directCalls != 1)
                        throw new Exception("Native listener Start subscription/initial-call drift");
                    Console.WriteLine("PASS native-listener-start-binding delegates=1 directCalls=1");
                }
            }
        }
        catch (Exception e) { failures++; Console.WriteLine("FAIL " + e); }
        finally { foreach (var assembly in assemblies) assembly.Dispose(); }
        Console.WriteLine("SUMMARY sites=4 failures=" + failures + " nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
