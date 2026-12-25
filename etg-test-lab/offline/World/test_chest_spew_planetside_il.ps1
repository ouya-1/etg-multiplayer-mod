param([string]$GameRoot = $env:ETGM_GAME_ROOT)
$ErrorActionPreference = 'Stop'
if (!$GameRoot) { $GameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' }
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$core = Join-Path $GameRoot 'BepInEx/core'
$source = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerNpcPersonalRewards.cs'))
$member = [regex]::Match($source, '(?ms)^        public static void NpcPersonalChestSpewILManipulator\(.*?^        \}')
if (!$member.Success -or $source -notmatch 'typeof\(Chest\), "SpewContentsOntoGround", new Type\[\] \{ typeof\(List<Transform>\) \}\),\s*ilmanipulator: new HarmonyMethod\(hooks, "NpcPersonalChestSpewILManipulator"\)') { throw 'Missing chest registration or product method' }
$win = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerNpcWinchesterChestRecovery.cs'))
if ($win -notmatch '"SpewContentsOntoGround".*?\),\s*postfix: new HarmonyMethod\(hooks, "NpcWinchesterChestPresented"\)') { throw 'Missing Winchester postfix' }
$versions = @{'0Harmony'='2.9.0.0';'Mono.Cecil'='0.10.4.0';'MonoMod.Utils'='22.1.29.1'}
foreach ($key in $versions.Keys) {
    if ([Reflection.AssemblyName]::GetAssemblyName((Join-Path $core "$key.dll")).Version.ToString() -ne $versions[$key]) { throw "Unexpected $key version" }
}
$csharp = @'
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Utils;
using MonoMod.Cil;
using HarmonyLib;
using UnityEngine;
namespace UnityEngine { public class GameObject {} public struct Vector3 {} public class Transform {} public class Debug { public static int warnings; public static string lastWarning; public static void LogWarning(string m){warnings++;lastWarning=m;} } }
public class DebrisObject {}
public class Chest { public bool IsRainbowChest; public void SpewContentsOntoGround(List<Transform> ignored){} }
public class LootEngine {
    //SPEW_OVERLOADS
    public static List<DebrisObject> SpewLoot(List<GameObject> items){return null;}
}
public class EtgMultiplayerPlugin {
    public static EtgMultiplayerPlugin Instance;
    public void LogBoth(string s){throw new Exception(s);}
    public static Chest wrapped;
    public static List<DebrisObject> NpcPersonalChestSpewLoot(List<GameObject> items,Vector3 p,Chest chest){
        wrapped=chest;Fixture.trace+="wrapper ";return LootEngine.SpewLoot(items,p);
    }
    //PRODUCT_MEMBER
}
public static class Fixture {
    static MethodInfo Target=typeof(Chest).GetMethod("SpewContentsOntoGround");
    static MethodInfo Native=typeof(LootEngine).GetMethod("SpewLoot",BindingFlags.Public|BindingFlags.Static|BindingFlags.ExactBinding,
        null,new[]{typeof(List<GameObject>),typeof(Vector3)},null);
    static MethodInfo Get(string n){return typeof(Fixture).GetMethod(n);}
    public static string trace;
    static int matches,which;
    static bool checkedTargets,sawOwner;
    public static void PeerMarker(){trace+="peer ";}
    static Instruction earlyTarget, endTarget;
    static void Need(bool value,string reason){if(!value)throw new Exception(reason);}
    public static IEnumerable<CodeInstruction> Legacy(IEnumerable<CodeInstruction> input){
        foreach(var i in input){
            if(Equals(i.operand,Native)){yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
                i.operand=typeof(EtgMultiplayerPlugin).GetMethod("NpcPersonalChestSpewLoot");}
            yield return i;
        }
    }
    public static void Post(){trace+="postfix";}
    static bool Branch(Instruction i,int ordinal){
        if(i.OpCode!=OpCodes.Brfalse && i.OpCode!=OpCodes.Brfalse_S)return false;
        which=ordinal;
        ILLabel label;
        bool match=i.MatchBrfalse(out label);
        if(match)Need(label.Target==endTarget,"changed branch "+ordinal);
        return match;
    }
    public static void Five(ILContext il){
        sawOwner=il.Instrs.Any(i=>i.MatchCall(typeof(EtgMultiplayerPlugin).GetMethod("NpcPersonalChestSpewLoot")));
        var cursor=new ILCursor(il);
        Instruction anchor=null;
        while(cursor.TryGotoNext(MoveType.After,i=>i.MatchLdarg(0),i=>i.MatchLdfld<Chest>("IsRainbowChest"),i=>Branch(i,1),i=>i.MatchLdloc(1),i=>Branch(i,2))){
            matches++;anchor=il.Instrs[cursor.Index-5];
        }
        if(anchor!=null)new ILCursor(il).Goto(anchor,MoveType.Before).Emit(OpCodes.Call,Get("PeerMarker"));
        ILLabel early;
        checkedTargets=il.Instrs.Any(i=>i.MatchBrtrue(out early) && early.Target==earlyTarget);
    }
    public static void VerifyOwner(ILContext il){
        var branches=il.Instrs.Where(i=>i.OpCode.FlowControl==FlowControl.Cond_Branch).ToArray();
        var labels=branches.Select(i=>(ILLabel)i.Operand).ToArray();
        var destinations=labels.Select(l=>l.Target).ToArray();
        var locals=il.Body.Variables.ToArray();var handlers=il.Body.ExceptionHandlers.ToArray();
        EtgMultiplayerPlugin.NpcPersonalChestSpewILManipulator(il);
        Need(branches.All(il.Instrs.Contains) && labels.SequenceEqual(branches.Select(i=>(ILLabel)i.Operand))
            && destinations.SequenceEqual(labels.Select(l=>l.Target)) && locals.SequenceEqual(il.Body.Variables)
            && handlers.SequenceEqual(il.Body.ExceptionHandlers),"owner changed branch identity, local or EH");
    }
    static void RegisterIL(PatchInfo p,string owner,MethodInfo method){
        typeof(PatchInfo).GetMethod("AddILManipulators",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(p,new object[]{owner,new HarmonyMethod[]{new HarmonyMethod(method)}});
    }
    static DynamicMethodDefinition Body(int sites,params MethodInfo[] widerCalls){
        var d=new DynamicMethodDefinition(Target);var b=d.Definition.Body;b.Instructions.Clear();b.ExceptionHandlers.Clear();b.Variables.Clear();b.InitLocals=true;
        b.Variables.Add(new VariableDefinition(d.Module.ImportReference(typeof(List<DebrisObject>))));
        b.Variables.Add(new VariableDefinition(d.Module.TypeSystem.Boolean));
        b.Variables.Add(new VariableDefinition(d.Module.ImportReference(typeof(Vector3))));
        var g=b.GetILProcessor();var field=d.Module.ImportReference(typeof(Chest).GetField("IsRainbowChest"));
        earlyTarget=g.Create(OpCodes.Nop);endTarget=g.Create(OpCodes.Nop);
        g.Emit(OpCodes.Ldarg_0);g.Emit(OpCodes.Ldfld,field);g.Emit(OpCodes.Brtrue,earlyTarget);g.Append(earlyTarget);
        g.Emit(OpCodes.Ldnull);g.Emit(OpCodes.Call,d.Module.ImportReference(typeof(LootEngine).GetMethod("SpewLoot",new[]{typeof(List<GameObject>)})));g.Emit(OpCodes.Pop);
        for(int index=0;index<sites;index++){
            g.Emit(OpCodes.Ldnull);g.Emit(OpCodes.Ldloc_2);g.Emit(OpCodes.Call,d.Module.ImportReference(Native));g.Emit(OpCodes.Stloc_0);
        }
        foreach(var call in widerCalls){
            g.Emit(OpCodes.Ldnull);
            g.Emit(call.GetParameters()[1].ParameterType==typeof(Vector3)?OpCodes.Ldloc_2:OpCodes.Ldnull);
            g.Emit(OpCodes.Call,d.Module.ImportReference(call));g.Emit(OpCodes.Stloc_0);
        }
        // Stock 01E2..01EE. Reproduce the five instructions, not the byte padding.
        g.Emit(OpCodes.Ldarg_0);g.Emit(OpCodes.Ldfld,field);g.Emit(OpCodes.Brfalse,endTarget);g.Emit(OpCodes.Ldloc_1);g.Emit(OpCodes.Brfalse,endTarget);g.Emit(OpCodes.Nop);g.Append(endTarget);g.Emit(OpCodes.Ret);

        return d;
    }
    static void Order(bool old,bool peerFirst){
        matches=which=0;trace="";checkedTargets=sawOwner=false;
        using(var d=Body(1))using(var il=new ILContext(d.Definition)){
            var p=new PatchInfo();
            if(peerFirst)RegisterIL(p,"peer",Get("Five"));
            if(old)p.AddTranspiler(Get("Legacy"),"owner",400,null,null,false);
            else RegisterIL(p,"owner",Get("VerifyOwner"));
            if(!peerFirst)RegisterIL(p,"peer",Get("Five"));
            p.AddPostfix(Get("Post"),"winchester",400,null,null,false);
            bool cast=false;
            try{il.Invoke(c=>HarmonyLib.Public.Patching.HarmonyManipulator.Manipulate(Target,p,c));}
            catch(Exception e){for(Exception t=e;t!=null;t=t.InnerException)if(t is InvalidCastException)cast=true;if(!old||!cast)throw;}
            if(old){Need(cast && which==1 && matches==0,"old did not fail at first true brfalse");}
            else{
                Need(matches==1 && checkedTargets && which==2 && sawOwner==!peerFirst,"five anchors/decoy/order");
                var body=d.Definition.Body;
                Need(body.Instructions.Count(i=>(i.OpCode==OpCodes.Brfalse || i.OpCode==OpCodes.Brfalse_S) && i.Operand==endTarget)==2
                    && body.Instructions.Count(i=>(i.OpCode==OpCodes.Brtrue || i.OpCode==OpCodes.Brtrue_S) && i.Operand==earlyTarget)==1,"final branch destinations: "+String.Join(" | ",body.Instructions.Where(i=>i.OpCode.FlowControl==FlowControl.Cond_Branch).Select(i=>i.OpCode+" "+i.Operand.GetType().Name+" "+(i.Operand==endTarget)+"/"+(i.Operand==earlyTarget)).ToArray()));
                Need(body.Variables.Count>=3 && body.Variables[1].VariableType.FullName=="System.Boolean"
                    && body.ExceptionHandlers.Count==0,"local/EH");
                var chest=new Chest();
                d.Generate().Invoke(null,new object[]{chest,null});
                Need(ReferenceEquals(EtgMultiplayerPlugin.wrapped,chest),"wrapper lost original chest");
                Need(trace=="wrapper native peer postfix","execution order/counts: "+trace);
            }
        }
        Console.WriteLine("{0}, {1} first: {2}",old?"legacy":"candidate",peerFirst?"peer":"owner",old?"first brfalse InvalidCastException":"one match, native/wrapper/peer/postfix 1/1/1/1");
    }
    static void Mismatch(int sites,string name,params MethodInfo[] widerCalls){
        using(var d=Body(sites,widerCalls))using(var il=new ILContext(d.Definition)){
            bool boundary=sites==1;
            if(boundary){
                var call=il.Instrs.Single(instruction=>instruction.MatchCall(Native));
                il.IL.InsertBefore(call,il.IL.Create(OpCodes.Br,call));
            }
            il.Invoke(delegate(ILContext c){
                var ins=c.Instrs.ToArray();var op=ins.Select(i=>i.Operand).ToArray();var codes=ins.Select(i=>i.OpCode).ToArray();int warnings=Debug.warnings;
                EtgMultiplayerPlugin.NpcPersonalChestSpewILManipulator(c);
                Need(Debug.warnings==warnings+1 && Debug.lastWarning.Contains("count="+sites+" boundary="+boundary),name+": expected count="+sites+" diagnostic");
                Need(ins.Length==c.Instrs.Count,name+": changed instruction count");
                for(int i=0;i<ins.Length;i++)
                    Need(ReferenceEquals(ins[i],c.Instrs[i]) && codes[i]==c.Instrs[i].OpCode
                        && ReferenceEquals(op[i],c.Instrs[i].Operand),name+": partial change at "+i);
            });
        }
        Console.WriteLine("{0}: count={1} diagnosed, original instructions/opcodes/operands unchanged",name,sites);
    }
    public static void Run(string name){
        if(name=="exact"){
            Need(Native!=null,"positive fixture missing exact overload");
            foreach(bool peerFirst in new[]{false,true}){Order(true,peerFirst);Order(false,peerFirst);}
            Mismatch(0,"missing call");Mismatch(2,"duplicate exact call");Mismatch(1,"incoming branch to exact call");
        }
        else {
            Need(Native==null,"negative fixture unexpectedly has exact overload");
            var wider=typeof(LootEngine).GetMethods(BindingFlags.Public|BindingFlags.Static|BindingFlags.DeclaredOnly)
                .Where(m=>m.Name=="SpewLoot" && m.GetParameters().Length==2).ToArray();
            Need(wider.Length==(name=="both-overloads"?2:1),"incorrect wider fixture shape");
            foreach(var call in wider)Mismatch(0,name+" / "+call,call);
            if(wider.Length>1)Mismatch(0,name+" / both calls",wider);
        }
    }
}
public class Boot {
    static string core;
    public static int Main(string[] args){
        core=args[0];AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){var f=Path.Combine(core,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};
        try{Start(args[1]);return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static void Start(string name){Fixture.Run(name);}
}
'@
$temp = Join-Path ([IO.Path]::GetTempPath()) ('etgm-chest-spew-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
$cs = Join-Path $temp 'Fixture.cs'
$exe = Join-Path $temp 'Fixture.exe'
try {
    $variants = [ordered]@{
        'exact' = @('List<GameObject> items, Vector3 point')
        'wider-enumerable' = @('IEnumerable<GameObject> items, Vector3 point')
        'wider-object' = @('object items, Vector3 point')
        'wider-point' = @('List<GameObject> items, object point')
        'both-parameters-wider' = @('IEnumerable<GameObject> items, object point')
        'both-overloads' = @('IEnumerable<GameObject> items, Vector3 point', 'object items, Vector3 point')
    }
    $references = @('Mono.Cecil','0Harmony','MonoMod.Utils','MonoMod.RuntimeDetour') | ForEach-Object { '/r:'+(Join-Path $core "$_.dll") }
    $failures = foreach ($name in $variants.Keys) {
        $overloads = ($variants[$name] | ForEach-Object { "public static List<DebrisObject> SpewLoot($_){Fixture.trace+=`"native `"; return new List<DebrisObject>();}" }) -join [Environment]::NewLine
        [IO.File]::WriteAllText($cs,$csharp.Replace('//PRODUCT_MEMBER',$member.Value).Replace('//SPEW_OVERLOADS',$overloads))
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /nowarn:0618 "/out:$exe" @references $cs | Write-Host
        if ($LASTEXITCODE -ne 0) { "${name}: compile exit $LASTEXITCODE"; continue }
        & $exe $core $name | Write-Host
        if ($LASTEXITCODE -ne 0) { "${name}: execution exit $LASTEXITCODE" }
    }
    if ($failures) { throw ($failures -join '; ') }
} finally {
    foreach ($owned in @($cs,$exe)) { if ([IO.File]::Exists($owned)) { [IO.File]::Delete($owned) } }
    [IO.Directory]::Delete($temp,$false)
}
