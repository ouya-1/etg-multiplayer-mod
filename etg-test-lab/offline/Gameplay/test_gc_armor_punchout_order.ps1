param([string]$CoreDir=(Join-Path ${env:ProgramFiles(x86)} 'Steam/steamapps/common/Enter the Gungeon/BepInEx/core'))
$ErrorActionPreference = 'Stop'
foreach ($pair in @('0Harmony.dll=2.9.0.0','MonoMod.Utils.dll=22.1.29.1')) {
    $dll,$version = $pair.Split('=')
    if ([Reflection.AssemblyName]::GetAssemblyName((Join-Path $CoreDir $dll)).Version.ToString() -ne $version) { throw "Unexpected $dll version" }
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$file = Join-Path $root 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerPunchoutStars.cs'
$source = [IO.File]::ReadAllText($file)
$a = $source.IndexOf('        public static IEnumerable<CodeInstruction> PunchoutDamageTranspiler')
$b = $source.IndexOf('        // Single ACKs', $a)
if ($a -lt 0 -or $b -lt $a) { throw 'missing production transform/scope' }
$parts = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.IO;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using MonoMod.Cil;
using MonoMod.Utils;
using COp = Mono.Cecil.Cil.OpCodes;

public class Entry {
    public static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            string file = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        try { return RunFixture(); } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int RunFixture() { Run.MainTest();return 0; }
}

public enum CoreDamageTypes { X }
public enum DamageCategory { X }
public struct Vector2 { public int x; }
public class PixelCollider {}
public class SpeculativeRigidbody { public virtual bool get_ReflectProjectiles(){return false;} }
public class tk2dSpriteAnimator { public virtual bool QueryInvulnerabilityFrame(){return false;} }
public class Projectile { public Action<Projectile,SpeculativeRigidbody,bool> OnHitEnemy; }
public class PunchoutGunController { public void Hit(Projectile p,SpeculativeRigidbody r,bool f) {} public void Other(Projectile p,SpeculativeRigidbody r,bool f) {} }
public class HealthHaver {
 public virtual void ApplyDamage(float d, Vector2 v,string s,CoreDamageTypes t,DamageCategory c,bool f,PixelCollider p,bool cap) {
   Run.Check(d==4 && v.x==7 && s=="source" && (int)t==11 && (int)c==13 && f && Object.ReferenceEquals(p,Run.pixel) && !cap,"eight operands");
   Run.calls++; if(Run.atDamage!=null)Run.atDamage();
 }
}
public class EtgMultiplayerPlugin {
 public static EtgMultiplayerPlugin Instance; public bool IsClient,sessionStarted; public MethodInfo punchoutHandleEnemyHit; public PunchoutGunController punchoutDamageController;
'@
$tail = @'
}
public static class Run {
 public static int checks,calls,before,after,early,inputs; public static Action atDamage;
 public static PixelCollider pixel=new PixelCollider(); static HealthHaver hp=new HealthHaver(); public static HealthHaver H(){ inputs++; return hp; }
 public static float D(){inputs++;return 4;} public static Vector2 V(){inputs++;return new Vector2{x=7};}
 public static string S(){inputs++;return "source";} public static CoreDamageTypes T(){inputs++;return (CoreDamageTypes)11;}
 public static DamageCategory C(){inputs++;return (DamageCategory)13;} public static bool B(){inputs++;return true;}
 public static PixelCollider P(){inputs++;return pixel;} public static bool N(){inputs++;return false;}
 public static void Check(bool x,string tag){checks++;if(!x)throw new Exception(tag);}
 static readonly Type[] probes={typeof(SpeculativeRigidbody),typeof(tk2dSpriteAnimator)};
 static readonly string[] names={"get_ReflectProjectiles","QueryInvulnerabilityFrame"};
 public static void AndNot(){early++;} public static void MaybeForceVulnerable(){before++;} public static void ClearForceVulnerable(){after++;}
 public static void OldWrapper(){} static MethodInfo M(string n){return typeof(Run).GetMethod(n);}
 static CodeInstruction I(OpCode op,object v=null){return new CodeInstruction(op,v);}
 static readonly MethodInfo damage=typeof(HealthHaver).GetMethod("ApplyDamage");
 static bool Match(CodeInstruction x,OpCode code,MethodInfo m){return x.opcode==code && Equals(x.operand,m);}
 // GC 1.35.1 ArmorPiercingIL: five sequential single-predicate TryGotoNext calls,
 // After Reflect, After Query, After stloc 9, Before ApplyDamage, After the same ApplyDamage.
 static void GC(List<CodeInstruction>x) {
  int p=0;
  for(int i=0;i<probes.Length;i++) {
   int k=x.FindIndex(p,z=>Match(z,OpCodes.Callvirt,probes[i].GetMethod(names[i]))); if(k<0)return;
   x.Insert(k+1,I(OpCodes.Call,M("AndNot")));p=k+2;
  }
  p=x.FindIndex(p,z=>z.opcode==OpCodes.Stloc && ((LocalBuilder)z.operand).LocalIndex==9);if(p<0)return;
  p=x.FindIndex(p+1,z=>Match(z,OpCodes.Callvirt,damage));if(p<0)return;
  x.Insert(p,I(OpCodes.Call,M("MaybeForceVulnerable")));p=x.FindIndex(p+1,z=>Match(z,OpCodes.Callvirt,damage));if(p<0)return;
  x.Insert(p+1,I(OpCodes.Call,M("ClearForceVulnerable")));
 }
 static List<CodeInstruction> Wrap(List<CodeInstruction>x,ILGenerator g){return new List<CodeInstruction>(EtgMultiplayerPlugin.PunchoutDamageTranspiler(x,g));}
 // Capture values before invoking product code: comparing a shared CodeInstruction to itself cannot detect mutation.
 sealed class Snap {
  readonly CodeInstruction source; readonly OpCode opcode; readonly object operand; readonly Label[] labels;
  readonly ExceptionBlockType[] kinds; readonly Type[] catches;
  public Snap(CodeInstruction c){source=c;opcode=c.opcode;Array a=c.operand as Array;operand=a==null?c.operand:a.Clone();labels=c.labels.ToArray();
   kinds=new ExceptionBlockType[c.blocks.Count];catches=new Type[kinds.Length];for(int i=0;i<kinds.Length;i++){kinds[i]=c.blocks[i].blockType;catches[i]=c.blocks[i].catchType;}}
  public bool Same(CodeInstruction c){if(!Object.ReferenceEquals(source,c)||opcode!=c.opcode||labels.Length!=c.labels.Count||kinds.Length!=c.blocks.Count)return false;
   Array a=operand as Array,b=c.operand as Array;if(a==null){if(!Object.Equals(operand,c.operand))return false;}else{if(b==null||a.GetType()!=b.GetType()||a.Length!=b.Length)return false;
    for(int i=0;i<a.Length;i++)if(!Object.Equals(a.GetValue(i),b.GetValue(i)))return false;}
   for(int i=0;i<labels.Length;i++)if(!labels[i].Equals(c.labels[i]))return false;
   for(int i=0;i<kinds.Length;i++)if(kinds[i]!=c.blocks[i].blockType||catches[i]!=c.blocks[i].catchType)return false;return true;}
 }
 static Snap[] Freeze(List<CodeInstruction> x){return x.ConvertAll(c=>new Snap(c)).ToArray();}
 static bool Same(Snap[] saved,List<CodeInstruction>x){if(saved.Length!=x.Count)return false;for(int i=0;i<saved.Length;i++)if(!saved[i].Same(x[i]))return false;return true;}
 static int consumed; public static void Consume(int n){Check(n==1,"live value changed: "+n);consumed++;}
 static string phases; static bool phaseLive;
 public static IEnumerable<CodeInstruction> Tracked(IEnumerable<CodeInstruction> instructions,ILGenerator generator){phases+="P";var x=new List<CodeInstruction>(instructions);var saved=Freeze(x);var y=Wrap(x,generator);if(phaseLive)Check(Same(saved,x)&&Same(saved,y),"actual rejected phase changed IL");return y;}
 static Action<Projectile> Fixture(int mode) {
  DynamicMethod dm=new DynamicMethod("HandleDamage",typeof(void),new[]{typeof(Projectile)},typeof(Run).Module,true);
  ILGenerator g=dm.GetILGenerator(); LocalBuilder v=null;for(int i=0;i<10;i++)v=g.DeclareLocal(typeof(int));
  var x=new List<CodeInstruction>();for(int i=0;i<probes.Length;i++){x.Add(I(OpCodes.Newobj,probes[i].GetConstructor(Type.EmptyTypes)));x.Add(I(OpCodes.Callvirt,probes[i].GetMethod(names[i])));x.Add(I(OpCodes.Pop));}
  x.Add(I(OpCodes.Call,M("H")));x.Add(I(OpCodes.Ldc_I4_0));x.Add(I(OpCodes.Stloc,v));
  foreach(string n in new[]{"D","V","S","T","C","B","P","N"})x.Add(I(OpCodes.Call,M(n)));
  x.Add(I(OpCodes.Callvirt,damage));x.Add(I(OpCodes.Ret));
  if(mode==5){int q=x.Count-2;x[q]=I(OpCodes.Ldarg_0);x.Insert(q+1,I(OpCodes.Call,M("OldWrapper")));GC(x);
   Check(x.FindAll(z=>Match(z,OpCodes.Call,M("AndNot"))).Count==2 && !x.Exists(z=>Match(z,OpCodes.Call,M("MaybeForceVulnerable"))||Match(z,OpCodes.Call,M("ClearForceVulnerable"))),"old transform loses late hooks only");return null;}
  if(mode==6||mode==7){if(mode==6)x.Insert(x.Count-1,I(OpCodes.Callvirt,damage));else x[x.Count-2]=I(OpCodes.Callvirt,typeof(object).GetMethod("ToString"));var saved=Freeze(x);var y=Wrap(x,g);Check(y.Count==x.Count && !y.Exists(z=>z.blocks.Count!=0) && Same(saved,x) && Same(saved,y),"ambiguous/missing fail closed");return null;}
  if(mode==9 || mode==10){Label join=g.DefineLabel();x[0].labels.Add(join);
   x.Insert(0,I(mode==9?OpCodes.Ldc_I4_1:OpCodes.Nop));x.Insert(0,I(OpCodes.Brtrue,join));x.Insert(0,I(OpCodes.Ldc_I4_0));
   var saved=Freeze(x);var y=Wrap(x,g);if(mode==9){Check(y.Count==x.Count && Same(saved,x) && Same(saved,y),"incompatible predecessors refuse");for(int j=0;j<x.Count;j++)Check(Object.ReferenceEquals(x[j],y[j]),"rejected join identity");Check(x[3].labels.Count==1 && x[3].labels[0].Equals(join),"join label retained");}
   else Check(y.Count>x.Count,"equal predecessors accepted");return null;}
  if(mode>=11){Label mark=g.DefineLabel();x[x.Count-2].labels.Add(mark);Label start=g.DefineLabel();x[0].labels.Add(start);
   if(mode==11)x.Insert(0,I(OpCodes.Prefix1));if(mode==12){x.Insert(0,I(OpCodes.Switch,start));x.Insert(0,I(OpCodes.Ldc_I4_0));}
   if(mode==13)x.Insert(0,I(OpCodes.Br,new Label[]{start}));if(mode==14)x[0].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginCatchBlock,typeof(InvalidOperationException)));
   if(mode==15)x.Insert(0,I(OpCodes.Nop,23));if(mode==16){x.Insert(0,I(OpCodes.Switch,new Label[]{start,start}));x.Insert(0,I(OpCodes.Ldc_I4_0));x.Insert(0,I(OpCodes.Ldc_I4_1));}
   var saved=Freeze(x);var y=Wrap(x,g);Check(Same(saved,x)&&Same(saved,y),"illegal/unsupported stream changed: "+mode);return null;}
  if(mode==8){x[x.Count-2].labels.Add(g.DefineLabel());x.Insert(0,I(OpCodes.Ldc_I4_1));x.Insert(x.Count-1,I(OpCodes.Call,M("Consume")));var saved=Freeze(x);var unchanged=Wrap(x,g);
   Check(unchanged.Count==x.Count && Same(saved,x),"live bottom count");for(int j=0;j<x.Count;j++)Check(saved[j].Same(unchanged[j]),"live bottom immutable instruction");x=unchanged;}
  if(mode==4)GC(x);
  if(mode==1||mode==3||mode==4)x=Wrap(x,g);
  if(mode==2||mode==3)GC(x);
  Check(x.FindAll(z=>Match(z,OpCodes.Callvirt,damage)).Count==1,"one original call");
  foreach(var z in x){
   foreach(var label in z.labels)g.MarkLabel(label);
   foreach(var e in z.blocks){if(e.blockType==ExceptionBlockType.BeginExceptionBlock)g.BeginExceptionBlock();if(e.blockType==ExceptionBlockType.BeginFinallyBlock)g.BeginFinallyBlock();}
   if(z.operand==null)g.Emit(z.opcode);else if(z.operand is MethodInfo)g.Emit(z.opcode,(MethodInfo)z.operand);else if(z.operand is ConstructorInfo)g.Emit(z.opcode,(ConstructorInfo)z.operand);else g.Emit(z.opcode,(LocalBuilder)z.operand);
   foreach(var e in z.blocks)if(e.blockType==ExceptionBlockType.EndExceptionBlock)g.EndExceptionBlock();
  }
  return (Action<Projectile>)dm.CreateDelegate(typeof(Action<Projectile>));
 }
 // Only framework libraries execute: these instrumented methods preserve the GC 1.35.1
 // callback signatures, operands and order observed in its assembly metadata.
 static SpeculativeRigidbody expectedBody; static Projectile expectedShot; static bool force;
 public static bool PossiblyDisableArmor(Projectile p,SpeculativeRigidbody b){Check(p==expectedShot && b==expectedBody,"GC initializer args");return true;}
 public static bool GCAndNot(bool a,bool b){Check(b,"GC local");early++;return a && !b;}
 public static void GCMaybe(bool b,SpeculativeRigidbody target){Check(b && target==expectedBody && !force,"GC before args/order");force=true;before++;}
 public static void GCClear(SpeculativeRigidbody target){Check(target==expectedBody && force,"GC after args/order");force=false;after++;}
 public static void Target(Projectile p,SpeculativeRigidbody b){}
 static int gcMatches;
 public static void Armor(ILContext il){phases+="A";
  var c=new ILCursor(il);var flag=new Mono.Cecil.Cil.VariableDefinition(il.Method.Module.TypeSystem.Boolean);il.Body.Variables.Add(flag);
  c.Emit(COp.Ldarg_0);c.Emit(COp.Ldarg_1);c.Emit(COp.Call,M("PossiblyDisableArmor"));c.Emit(COp.Stloc,flag);
  if(!c.TryGotoNext(MoveType.After,i=>i.MatchCallvirt<SpeculativeRigidbody>("get_ReflectProjectiles")))return;
  c.Emit(COp.Ldloc,flag);c.Emit(COp.Call,M("GCAndNot"));gcMatches++;
  if(!c.TryGotoNext(MoveType.After,i=>i.MatchCallvirt<tk2dSpriteAnimator>("QueryInvulnerabilityFrame")))return;
  c.Emit(COp.Ldloc,flag);c.Emit(COp.Call,M("GCAndNot"));gcMatches++;
  if(!c.TryGotoNext(MoveType.After,i=>i.MatchStloc(9)))return;gcMatches++;
  if(!c.TryGotoNext(MoveType.Before,i=>i.MatchCallvirt<HealthHaver>("ApplyDamage")))return;
  c.Emit(COp.Ldloc,flag);c.Emit(COp.Ldarg_1);c.Emit(COp.Call,M("GCMaybe"));gcMatches++;
  if(!c.TryGotoNext(MoveType.After,i=>i.MatchCallvirt<HealthHaver>("ApplyDamage")))return;
  c.Emit(COp.Ldarg_1);c.Emit(COp.Call,M("GCClear"));gcMatches++;
 }
 static void Add(PatchInfo info,string reg,MethodInfo method){
  typeof(PatchInfo).GetMethod(reg,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(info,new object[]{method.Name,new[]{new HarmonyMethod(method)}});
 }
 static void Actual(bool reverse,bool live,bool forced,Projectile sample,PunchoutGunController owner,PunchoutGunController sentinel){
  MethodInfo target=M("Target");using(var dm=new DynamicMethodDefinition(target)){
   var body=dm.Definition.Body;body.Instructions.Clear();body.Variables.Clear();body.InitLocals=true;var mod=dm.Definition.Module;var il=body.GetILProcessor();
   for(int n=0;n<10;n++)body.Variables.Add(new Mono.Cecil.Cil.VariableDefinition(mod.TypeSystem.Int32));
   if(live)il.Emit(COp.Ldc_I4_1);
   for(int i=0;i<probes.Length;i++){il.Emit(COp.Newobj,mod.ImportReference(probes[i].GetConstructor(Type.EmptyTypes)));il.Emit(COp.Callvirt,mod.ImportReference(probes[i].GetMethod(names[i])));il.Emit(COp.Pop);}
   il.Emit(COp.Call,mod.ImportReference(M("H")));il.Emit(COp.Ldc_I4_0);il.Emit(COp.Stloc,body.Variables[9]);
   foreach(string n in new[]{"D","V","S","T","C","B","P","N"})il.Emit(COp.Call,mod.ImportReference(M(n)));
   il.Emit(COp.Callvirt,mod.ImportReference(damage));if(live)il.Emit(COp.Call,mod.ImportReference(M("Consume")));il.Emit(COp.Ret);
   var info=new PatchInfo();phases="";phaseLive=live;gcMatches=0;consumed=0;
   if(!forced && reverse)Add(info,"AddILManipulators",M("Armor"));
   Add(info,"AddTranspilers",M("Tracked"));if(!forced && !reverse)Add(info,"AddILManipulators",M("Armor"));
   if(forced && reverse)using(var ctx=new ILContext(dm.Definition))ctx.Invoke(Armor);
   using(var ctx=new ILContext(dm.Definition))ctx.Invoke(c=>HarmonyManipulator.Manipulate(target,info,c));
   if(forced && !reverse)using(var ctx=new ILContext(dm.Definition))ctx.Invoke(Armor);
   Check(phases==(forced && reverse?"AP":"PA"),"actual stage order: "+phases);
   Check(gcMatches==5,"real five matches:"+gcMatches);Check(body.ExceptionHandlers.Count==(live?0:1),"real EH count: "+body.ExceptionHandlers.Count);
   if(!live){var h=body.ExceptionHandlers[0];Check(h.HandlerType==Mono.Cecil.Cil.ExceptionHandlerType.Finally && h.TryStart!=null && h.HandlerStart!=null,"finally regions");int leaves=0,ends=0,targets=0;
    foreach(var ins in body.Instructions){if(ins.OpCode==COp.Leave || ins.OpCode==COp.Leave_S)leaves++;if(ins.OpCode==COp.Endfinally)ends++;if(ins.MatchCallvirt<HealthHaver>("ApplyDamage"))targets++;}
    Check(leaves>=1 && ends==1 && targets==1,"EH leave/endfinally + unique target");}
   expectedBody=new SpeculativeRigidbody();expectedShot=sample;force=false;
   var generated=dm.Generate();var dyn=generated as DynamicMethod;var kind=typeof(Action<Projectile,SpeculativeRigidbody>);var f=(Action<Projectile,SpeculativeRigidbody>)(dyn==null?Delegate.CreateDelegate(kind,generated):dyn.CreateDelegate(kind));
   var plug=EtgMultiplayerPlugin.Instance;inputs=before=after=calls=early=0;atDamage=delegate{Check(plug.punchoutDamageController==(live?sentinel:owner) && force,"real attribution/GC prehook");};f(sample,expectedBody);
   Check(inputs==9 && calls==1 && before==1 && after==1 && early==2 && !force && plug.punchoutDamageController==sentinel,"real counts/restore");
   if(!live){atDamage=delegate{throw new InvalidOperationException("original");};try{f(sample,expectedBody);throw new Exception("missing throw");}catch(InvalidOperationException ex){Check(ex.Message=="original" && plug.punchoutDamageController==sentinel,"real unwind");}}
   Check(consumed==(live?1:0),"consumed live bottom once");Console.WriteLine("forced="+forced+" reverse="+reverse+" actual="+phases+" live-bottom="+live+" five matches; delegate executed");
  }
 }
 public static void MainTest(){
  var plug=new EtgMultiplayerPlugin{IsClient=true,sessionStarted=true,punchoutHandleEnemyHit=typeof(PunchoutGunController).GetMethod("Hit")};EtgMultiplayerPlugin.Instance=plug;
  var outer=new PunchoutGunController();var inner=new PunchoutGunController();var sentinel=new PunchoutGunController();
  var p=new Projectile{OnHitEnemy=outer.Hit};p.OnHitEnemy+=inner.Other;
  var q=new Projectile{OnHitEnemy=inner.Hit};plug.punchoutDamageController=sentinel;
  for(int m=0;m<5;m++){var f=Fixture(m);bool scoped=m==1||m>=3;bool hooks=m>=2;
   before=after=early=calls=inputs=0;atDamage=delegate {Check(plug.punchoutDamageController==(scoped?outer:sentinel),"attribution");};f(p);
   Check(inputs==9 && calls==1 && before==(hooks?1:0) && after==before && early==(hooks?2:0) && plug.punchoutDamageController==sentinel,"normal order "+m);
   if(!scoped)continue;
   atDamage=delegate {Check(plug.punchoutDamageController==outer,"outer");atDamage=delegate{Check(plug.punchoutDamageController==inner,"inner");throw new InvalidOperationException("original");};
    try{f(q);throw new Exception("no inner throw");}catch(InvalidOperationException){Check(plug.punchoutDamageController==outer,"inner unwind");}throw new InvalidOperationException("outer");};
   try{f(p);throw new Exception("missing outer throw");}catch(InvalidOperationException){Check(plug.punchoutDamageController==sentinel,"outer unwind");}
   plug.IsClient=false;atDamage=delegate {Check(plug.punchoutDamageController==sentinel,"host");};f(q);plug.IsClient=true;
   plug.sessionStarted=false;f(q);plug.sessionStarted=true;
   atDamage=delegate {Check(plug.punchoutDamageController==null,"unrelated source");};f(new Projectile{OnHitEnemy=inner.Other});
  }
  Fixture(5);Fixture(6);Fixture(7);Console.WriteLine("legacy assertions="+checks+" modes=native,our-only,GC-only,our-GC,GC-our,old-red,duplicate,wrong");
  atDamage=delegate{Check(plug.punchoutDamageController==sentinel,"live int refused");};calls=0;Fixture(9);Fixture(10);Fixture(8)(p);Check(calls==1,"live int native call");
  Check(consumed==1,"direct consumed live bottom");for(int m=11;m<=16;m++)Fixture(m);
  foreach(bool forced in new[]{false,true})foreach(bool rev in new[]{false,true})foreach(bool live in new[]{false,true})Actual(rev,live,forced,p,outer,sentinel);
  Console.WriteLine("PASS assertions="+checks);
 }
}
'@
$tempBase = [IO.Path]::GetTempPath()
$dir = [IO.Directory]::CreateDirectory((Join-Path $tempBase ('etgm-punchout-'+[guid]::NewGuid().ToString('N')))).FullName
$cs = Join-Path $dir 'Fixture.cs'
$exe = Join-Path $dir 'Fixture.exe'
try {
    [IO.File]::WriteAllText($cs,($parts+[Environment]::NewLine+$source.Substring($a,$b-$a)+$tail))
    $refs=@('0Harmony.dll','MonoMod.Utils.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll') | ForEach-Object {'/r:'+(Join-Path $CoreDir $_)}
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /optimize+ /target:exe "/out:$exe" @refs $cs
    if ($LASTEXITCODE -ne 0) { throw "Fixture compilation exit $LASTEXITCODE" }
    & $exe $CoreDir
    if ($LASTEXITCODE -ne 0) { throw "Fixture exit $LASTEXITCODE" }
} finally {
    if([IO.File]::Exists($exe)){[IO.File]::Delete($exe)}
    if([IO.File]::Exists($cs)){[IO.File]::Delete($cs)}
    [IO.Directory]::Delete($dir,$false)
}
