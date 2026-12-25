#requires -Version 7.0
param([string]$GameRoot=(Join-Path ${env:ProgramFiles(x86)} 'Steam/steamapps/common/Enter the Gungeon'))
$ErrorActionPreference='Stop'
$core=Join-Path $GameRoot 'BepInEx/core'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerHitCallbacksRoomItems.cs'))
$start=$src.IndexOf('        private static readonly System.Collections.Generic.Dictionary<int, string> rackOverrideKeys')
$end=$src.IndexOf('        private static GameObject ResolveMagazineRackPrefab()', $start)
if($start -lt 0 -or $end -le $start){throw 'MagazineRack projection missing'}
$product=$src.Substring($start,$end-$start)
if($product -notmatch 'ilmanipulator:\s*key' -or $product -match 'transpiler:\s*key'){throw 'MagazineRack hook registration changed'}
$fixture=@'
using System;
using System.IO;
using System.Reflection;
using System.Linq;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.Utils;
using OpCodes = Mono.Cecil.Cil.OpCodes;

public class MagazineRack {
    public int id;
    public int GetInstanceID() { return id; }
    public void Update() {} public void LateUpdate() {} public void OnDestroy() {}
}
public class EtgMultiplayerPlugin {
    public static EtgMultiplayerPlugin Instance;
    public bool sessionStarted;
@@PROD@@
        private static System.Collections.Generic.IEnumerable<CodeInstruction> MagazineRackKeyTranspiler(
            System.Collections.Generic.IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            MethodInfo key = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MagazineRackOverrideKey");
            int count = 0;
            foreach (CodeInstruction original in instructions)
            {
                if (original.opcode != System.Reflection.Emit.OpCodes.Ldstr || !Equals(original.operand, "MagazineRack"))
                {
                    yield return original;
                    continue;
                }
                CodeInstruction rack = new CodeInstruction(original);
                rack.opcode = System.Reflection.Emit.OpCodes.Ldarg_0;
                rack.operand = null;
                yield return rack;
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call, key);
                count++;
            }
            int expected = __originalMethod.Name == "Update" ? 4 : (__originalMethod.Name == "LateUpdate" ? 1 : 2);
            if (count != expected) throw new InvalidOperationException("MagazineRack override sites: " + count);
        }
    static MethodInfo M(string n) { return typeof(EtgMultiplayerPlugin).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic); }
    static void Check(bool ok,string msg) { if (!ok) throw new Exception(msg); }
    static int match,beamCalls;
    static bool sawKey;
    static readonly System.Collections.Generic.List<string> keys=new System.Collections.Generic.List<string>();
    static Instruction expectedTarget;
    static void Beam(MagazineRack rack,int value) { beamCalls++; }
    static void Observe(string key) { keys.Add(key); }
    static void Ggv(ILContext il) {
        sawKey=expectedTarget.OpCode==OpCodes.Ldarg_0;
        ILLabel l=null; var c=new ILCursor(il);
        Func<Instruction,bool> a=i=>i.MatchLdloc(0), b=i=>i.MatchBrtrue(out l);
        Check(c.TryGotoNext(MoveType.AfterLabel,a,b),"GGV cursor missed");
        Check(l!=null && Object.ReferenceEquals(l.Target,expectedTarget),"GGV branch target changed");
        c.Emit(OpCodes.Ldarg_0); c.Emit(OpCodes.Ldloc_1); c.Emit(OpCodes.Call,M("Beam")); match++;
        var rest=new ILCursor(il); int total=0;
        while(rest.TryGotoNext(MoveType.After,a,b)) total++;
        Check(total==1,"GGV match count "+total);
    }
    static Patch P(string n,int index) { return new Patch(new HarmonyMethod(M(n)),index,n); }
    static void Run(string name,int n,bool old,bool key,bool ggv,bool reverse,bool mismatch) {
        var m=typeof(MagazineRack).GetMethod(name);
        using(var d=new DynamicMethodDefinition(m)) {
            var body=d.Definition.Body; body.Instructions.Clear();body.Variables.Clear();body.InitLocals=true;
            body.Variables.Add(new VariableDefinition(d.Module.TypeSystem.Int32));body.Variables.Add(new VariableDefinition(d.Module.TypeSystem.Int32));
            var p=body.GetILProcessor(); var dest=p.Create(OpCodes.Ldstr,"MagazineRack"); expectedTarget=dest;
            p.Emit(OpCodes.Ldc_I4_0);p.Emit(OpCodes.Stloc_0);p.Emit(OpCodes.Ldloc_0);p.Emit(OpCodes.Brtrue,dest);p.Emit(OpCodes.Nop);
            var observe=d.Module.ImportReference(M("Observe"));
            var sites=new System.Collections.Generic.List<Instruction>();p.Append(dest);sites.Add(dest);p.Emit(OpCodes.Call,observe);
            for(int i=1;i<n;i++){var s=p.Create(OpCodes.Ldstr,"MagazineRack");sites.Add(s);p.Append(s);p.Emit(OpCodes.Call,observe);}p.Emit(OpCodes.Ret);
            var info=new PatchInfo(); var k=P(old?"MagazineRackKeyTranspiler":"MagazineRackKeyILManipulator",reverse?1:0);var g=P("Ggv",reverse?0:1);
            if(key && old)info.transpilers=new[]{k};
            if(key && !old && ggv)info.ilmanipulators=reverse?new[]{g,k}:new[]{k,g};
            else if(key && !old)info.ilmanipulators=new[]{k};else if(ggv)info.ilmanipulators=new[]{g};
            if(key && name=="OnDestroy")info.postfixes=new[]{P("MagazineRackDestroyedPostfix",2)};
            match=0; bool caught=false;
            using(var ctx=new ILContext(d.Definition))ctx.Invoke(delegate(ILContext il){
                var orig=il.Instrs.ToArray();var codes=orig.Select(i=>i.OpCode).ToArray();var ops=orig.Select(i=>i.Operand).ToArray();
                try{if(mismatch)MagazineRackKeyILManipulator(il,m); else HarmonyManipulator.Manipulate(m,info,il);}
                catch(Exception e){for(Exception t=e;t!=null;t=t.InnerException){
                    if(old&&key&&ggv&&t is InvalidCastException){caught=true;break;}
                    if(mismatch&&t is InvalidOperationException&&t.Message.Contains("expected 4, found "+n)){caught=true;break;}}
                    if(!caught)throw;
                }
                if(mismatch){Check(caught && il.Instrs.SequenceEqual(orig) && orig.Select(i=>i.OpCode).SequenceEqual(codes) && orig.Select(i=>i.Operand).SequenceEqual(ops),"partial mutation");return;}
                if(old&&key&&ggv){Check(caught,"missing historical InvalidCastException");return;}
                Check(match==(ggv?1:0),"GGV apply count");
                if(key && ggv)Check(sawKey==!reverse,"GGV/rack execution order");
                Check(il.Instrs.Count(i=>i.Operand is MethodReference && ((MethodReference)i.Operand).Name=="MagazineRackOverrideKey")==(key?n:0),"key call count "+name);
                if(key&&!old)Check(sites.All(s=>il.Instrs.Contains(s)&&s.OpCode==OpCodes.Ldarg_0&&s.Next.OpCode==OpCodes.Call),"instruction identity "+name);
                if(ggv) {
                    var edge=il.Instrs.Single(i=>i.OpCode==OpCodes.Brtrue || i.OpCode==OpCodes.Brtrue_S);
                    var label=edge.Operand as ILLabel;
                    Check(label!=null && label.Target==expectedTarget,"post-composition branch identity");
                    Check(il.Instrs.Count(i=>i.Operand is MethodReference && ((MethodReference)i.Operand).Name=="Beam")==1,"beam insertion");
                }
                if(name=="OnDestroy")Check(il.Instrs.Count(i=>i.Operand is MethodReference && ((MethodReference)i.Operand).Name=="MagazineRackDestroyedPostfix")==1,"destroy postfix insertion");
            });
            if(old || mismatch)return;
            keys.Clear();beamCalls=0;
            var rack=new MagazineRack{id=42};
            d.Generate().Invoke(null,new object[]{rack});
            Check(keys.Count==n && keys.All(value=>value==(key?"MagazineRack:42":"MagazineRack")),"executed keys "+name);
            Check(beamCalls==(ggv?1:0),"executed beam count");
            if(name=="OnDestroy")Check(!rackOverrideKeys.ContainsKey(rack.id),"executed destruction postfix");
        }
    }
    // Stock has no exception handlers in these methods. Deliberately put a protected-region
    // boundary on the literal to prove that identity, not just byte-equivalence, survives.
    static void CheckEh() {
        var m=typeof(MagazineRack).GetMethod("LateUpdate");
        using(var d=new DynamicMethodDefinition(m)) {
            var b=d.Definition.Body; b.Instructions.Clear();
            var p=b.GetILProcessor(); var site=p.Create(OpCodes.Ldstr,"MagazineRack");
            var fin=p.Create(OpCodes.Nop);var end=p.Create(OpCodes.Ret);
            p.Append(site);p.Emit(OpCodes.Pop);p.Emit(OpCodes.Leave,end);p.Append(fin);p.Emit(OpCodes.Endfinally);p.Append(end);
            var h=new ExceptionHandler(ExceptionHandlerType.Finally){TryStart=site,TryEnd=fin,HandlerStart=fin,HandlerEnd=end};
            b.ExceptionHandlers.Add(h);
            using(var ctx=new ILContext(d.Definition))ctx.Invoke(delegate(ILContext il){
                MagazineRackKeyILManipulator(il,m);
                Check(b.ExceptionHandlers.Count==1 && h.TryStart==site && site.OpCode==OpCodes.Ldarg_0 &&
                    site.Next.OpCode==OpCodes.Call && h.TryEnd==fin && h.HandlerStart==fin && h.HandlerEnd==end,"EH boundary");
            });
        }
    }
    public static int Exercise() {
        Instance=new EtgMultiplayerPlugin(); Instance.sessionStarted=true;
        foreach(bool rev in new[]{false,true})foreach(bool old in new[]{true,false}){
            Run("Update",4,old,!rev,rev,rev,false); Run("Update",4,old,true,true,rev,false);
            Console.WriteLine("{0} {1}: first stage OK; combined {2}",old?"old":"new",rev?"GGV-first":"rack-first",old?"InvalidCastException":"1 ILLabel match, executed 4 keys and 1 beam");}
        Run("LateUpdate",1,false,true,false,false,false);Run("OnDestroy",2,false,true,false,false,false);CheckEh();
        Run("Update",3,false,true,false,false,true);Run("Update",5,false,true,false,false,true);
        var a=new MagazineRack{id=10};var b=new MagazineRack{id=20};
        var ak=MagazineRackOverrideKey(a);var bk=MagazineRackOverrideKey(b);
        Check(ak=="MagazineRack:10"&&bk=="MagazineRack:20","online keys");
        Instance.sessionStarted=false; Check(MagazineRackOverrideKey(a)==ak,"cached online identity");
        MagazineRackDestroyedPostfix(a);Check(!rackOverrideKeys.ContainsKey(10)&&rackOverrideKeys.ContainsKey(20)&&MagazineRackOverrideKey(b)==bk,"destroy isolation");Check(MagazineRackOverrideKey(a)=="MagazineRack","offline key");
        var active=new System.Collections.Generic.HashSet<string>{ak,bk};
        Check(!active.Contains("MagazineRack"),"fixed third-party key should not see online per-rack overrides");
        Console.WriteLine("LateUpdate/OnDestroy = 1/2; destruction postfix executed; EH boundary preserved; counts 3/5 refused without edits");
        Console.WriteLine("Per-rack cache, isolated destruction and offline key OK; fixed GGV key still misses online overrides (not a gameplay fix)."); return 0;
    }
}
class Entry {
    public static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string file=Path.Combine(args[0],new AssemblyName(request.Name).Name+".dll");
            return File.Exists(file)?Assembly.LoadFrom(file):null;
        };
        try { return EtgMultiplayerPlugin.Exercise(); }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
'@
$fixture=$fixture.Replace('@@PROD@@',$product)
$required=[ordered]@{'0Harmony'='2.9.0.0';'MonoMod.Utils'='22.1.29.1';'Mono.Cecil'='0.10.4.0';'MonoMod.RuntimeDetour'='22.1.29.1'}
$ref=foreach($lib in $required.Keys){
    $path=Join-Path $core ($lib+'.dll')
    $version=[Reflection.AssemblyName]::GetAssemblyName($path).Version.ToString()
    if($version -ne $required[$lib]){throw "$lib version $version (expected $($required[$lib]))"}
    '/r:'+$path
}
$tmp=[IO.Directory]::CreateTempSubdirectory('etgm-rack-').FullName
$source=Join-Path $tmp 'RackFixture.cs';$exe=Join-Path $tmp 'RackFixture.exe'
try {
    [IO.File]::WriteAllText($source,$fixture,[Text.UTF8Encoding]::new($true))
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /target:exe "/out:$exe" $ref $source
    if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
    & $exe $core
    exit $LASTEXITCODE
} finally {
    [IO.File]::Delete($source)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($tmp,$false)
}
