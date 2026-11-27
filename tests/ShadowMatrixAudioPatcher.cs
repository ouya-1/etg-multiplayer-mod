using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Matrix-only, in-memory preloader: mute this player's Wwise output before Init returns.
// This never opens the Windows mixer or changes preferences shared by another process.
public static class ShadowMatrixAudioPatcher
{
    public static IEnumerable<string> TargetDLLs { get { return new[] { "Assembly-CSharp.dll" }; } }

    public static void Patch(AssemblyDefinition assembly)
    {
        string runtime = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(ShadowMatrixAudioPatcher).Assembly.Location), "../.."));
        ModuleDefinition m = assembly.MainModule;
        TypeDefinition ak = m.Types.Single(t => t.Name == "AkSoundEngine");
        MethodDefinition init = ak.Methods.Single(f => f.Name == "Init");
        MethodDefinition mute = ak.Methods.Single(f => f.Name == "SetOutputVolume");
        int ok = (int)m.Types.Single(t => t.Name == "AKRESULT").Fields.Single(f => f.Name == "AK_Success").Constant;
        Instruction ret = init.Body.Instructions.Single(i => i.OpCode == OpCodes.Ret);
        ILProcessor il = init.Body.GetILProcessor();
        // Leave the original Init result on the stack for the caller.
        il.InsertBefore(ret, il.Create(OpCodes.Dup));
        il.InsertBefore(ret, il.Create(OpCodes.Ldc_I4, ok));
        il.InsertBefore(ret, il.Create(OpCodes.Bne_Un, ret));
        il.InsertBefore(ret, il.Create(OpCodes.Ldc_I8, 0L)); // this instance's primary output
        il.InsertBefore(ret, il.Create(OpCodes.Ldc_R4, 0f));
        il.InsertBefore(ret, il.Create(OpCodes.Call, mute));
        il.InsertBefore(ret, il.Create(OpCodes.Ldc_I4, ok));
        Instruction marker = il.Create(OpCodes.Ldstr, Path.Combine(runtime, "wwise-muted.txt"));
        il.InsertBefore(ret, il.Create(OpCodes.Beq, marker));
        il.InsertBefore(ret, il.Create(OpCodes.Ldc_I4, 87));
        il.InsertBefore(ret, il.Create(OpCodes.Call, m.ImportReference(typeof(Environment).GetMethod("Exit", new[] { typeof(int) }))));
        il.InsertBefore(ret, marker);
        il.InsertBefore(ret, il.Create(OpCodes.Ldstr, "SetOutputVolume(0, 0) = AK_Success"));
        il.InsertBefore(ret, il.Create(OpCodes.Call, m.ImportReference(typeof(File).GetMethod("WriteAllText", new[] { typeof(string), typeof(string) }))));
    }
}
